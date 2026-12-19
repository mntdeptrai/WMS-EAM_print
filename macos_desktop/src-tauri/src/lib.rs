mod rfid_serial;

use base64::Engine;
use rfid_serial::{RfidSerialState, RfidStatus, SerialPortInfo};
use serde::{Deserialize, Serialize};
use sidelax_core::labels::{
    format_counter, CounterSequenceMethod, CounterSequenceSettings, CounterUnderflowBehavior,
};
use std::collections::HashMap;
use std::fs;
use std::io::{Read, Write};
use std::net::{SocketAddr, TcpStream, ToSocketAddrs};
use std::path::PathBuf;
use std::process::{Command, Stdio};
use std::time::Duration;
use tauri::Manager;

const CODE128_PATTERNS: [&str; 107] = [
    "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212",
    "221213", "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221",
    "223211", "221132", "221231", "213212", "223112", "312131", "311222", "321122", "321221",
    "312212", "322112", "322211", "212123", "212321", "232121", "111323", "131123", "131321",
    "112313", "132113", "132311", "211313", "231113", "231311", "112133", "112331", "132131",
    "113123", "113321", "133121", "313121", "211331", "231131", "213113", "213311", "213131",
    "311123", "311321", "331121", "312113", "312311", "332111", "314111", "221411", "431111",
    "111224", "111422", "121124", "121421", "141122", "141221", "112214", "112412", "122114",
    "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111", "111242",
    "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
    "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311",
    "113141", "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
];

#[derive(Deserialize)]
struct RfidConfigInput {
    #[serde(default)]
    enabled: bool,
    #[serde(default)]
    memory_bank: String,
    #[serde(default)]
    payload_encoding: String,
    #[serde(default)]
    word_offset: i32,
    #[serde(default)]
    read_write_position_dots: i32,
    #[serde(default)]
    void_on_error_length_dots: i32,
    #[serde(default = "default_retry")]
    retry_count: i32,
    #[serde(default)]
    on_error_action: String,
    #[serde(default)]
    access_password: String,
    #[serde(default)]
    lock_after_write: bool,
}

fn default_retry() -> i32 {
    3
}

#[derive(Serialize)]
struct ApiResponse {
    ok: bool,
    status: u16,
    body: String,
}

#[tauri::command]
async fn api_request(
    method: String,
    base_url: String,
    endpoint: String,
    body: Option<String>,
) -> Result<ApiResponse, String> {
    let base = base_url.trim().trim_end_matches('/');
    let path = if endpoint.starts_with('/') {
        endpoint
    } else {
        format!("/{endpoint}")
    };
    let url = format!("{base}{path}");

    let client = reqwest::Client::builder()
        .timeout(Duration::from_secs(12))
        .build()
        .map_err(|e| e.to_string())?;

    let mut req = match method.to_uppercase().as_str() {
        "POST" => client.post(&url),
        "PUT" => client.put(&url),
        "DELETE" => client.delete(&url),
        "PATCH" => client.patch(&url),
        _ => client.get(&url),
    };

    if let Some(payload) = body {
        req = req
            .header("Content-Type", "application/json")
            .body(payload);
    }

    let resp = req.send().await.map_err(|e| e.to_string())?;
    let status = resp.status().as_u16();
    let ok = resp.status().is_success();
    let text = resp.text().await.unwrap_or_default();
    Ok(ApiResponse {
        ok,
        status,
        body: text,
    })
}

#[tauri::command]
fn encode_code128(text: String) -> String {
    if text.is_empty() {
        return String::new();
    }
    let mut codes: Vec<usize> = Vec::with_capacity(text.len() + 3);
    codes.push(104);
    let mut checksum: usize = 104;
    let mut pos: usize = 1;
    for ch in text.chars() {
        let code = ch as u32;
        let clamped = if (32..=126).contains(&code) {
            (code - 32) as usize
        } else {
            0
        };
        codes.push(clamped);
        checksum += clamped * pos;
        pos += 1;
    }
    codes.push(checksum % 103);
    codes.push(106);

    let mut modules = String::with_capacity(codes.len() * 11 + 24);
    for _ in 0..10 {
        modules.push('0');
    }
    for c in codes {
        let pat = CODE128_PATTERNS[c];
        let mut is_bar = true;
        for b in pat.bytes() {
            let w = (b - b'0') as usize;
            let ch = if is_bar { '1' } else { '0' };
            for _ in 0..w {
                modules.push(ch);
            }
            is_bar = !is_bar;
        }
    }
    for _ in 0..10 {
        modules.push('0');
    }
    modules
}

#[tauri::command]
fn generate_auto_epc24(prefix: String, epoch_ms: u64, seq: i64) -> String {
    let mut clean_prefix = String::new();
    for ch in prefix.trim().to_uppercase().chars() {
        if ch.is_ascii_hexdigit() && clean_prefix.len() < 12 {
            clean_prefix.push(ch);
        }
    }
    if clean_prefix.len() < 2 {
        clean_prefix = "E280".to_string();
    }
    let settings = CounterSequenceSettings {
        pad_length: 4,
        method: CounterSequenceMethod::Numeric,
        lowercase: false,
        preserve_width: false,
        every: 1,
        reset_after: 0,
        underflow: CounterUnderflowBehavior::Stop,
    };
    let mut seq_part = format_counter(settings, seq);
    if seq_part.len() > 4 {
        seq_part = seq_part[seq_part.len() - 4..].to_string();
    }
    let time_hex = format!("{:012X}", epoch_ms & 0xFFFF_FFFF_FFFF);
    let body_budget = 24usize.saturating_sub(seq_part.len());
    let mut body = format!("{clean_prefix}{time_hex}");
    if body.len() > body_budget {
        let take_time = body_budget.saturating_sub(clean_prefix.len());
        let trimmed_time = if take_time > 0 {
            &time_hex[time_hex.len().saturating_sub(take_time)..]
        } else {
            ""
        };
        body = format!("{clean_prefix}{trimmed_time}");
        body.truncate(body_budget);
    }
    while body.len() < body_budget {
        body.push('0');
    }
    format!("{body}{seq_part}")
}

fn normalize_hex(input: &str) -> Result<String, String> {
    let mut out = String::with_capacity(input.len());
    for ch in input.chars() {
        if ch.is_whitespace() || ch == '-' {
            continue;
        }
        if !ch.is_ascii_hexdigit() {
            return Err(format!("Dữ liệu RFID HEX chứa ký tự không hợp lệ: '{ch}'"));
        }
        out.push(ch.to_ascii_uppercase());
    }
    Ok(out)
}

#[tauri::command]
fn build_rfid_zpl(config_json: String, raw_payload: String) -> Result<String, String> {
    let cfg: RfidConfigInput =
        serde_json::from_str(&config_json).map_err(|e| format!("Cấu hình RFID không hợp lệ: {e}"))?;
    if !cfg.enabled {
        return Ok(String::new());
    }
    let payload = raw_payload.trim();
    if payload.is_empty() {
        return Err("Dữ liệu RFID trống. Hãy kiểm tra trường RFID EPC trên dòng được chọn.".into());
    }

    let is_user = cfg.memory_bank.eq_ignore_ascii_case("USER");
    let is_ascii = cfg.payload_encoding.eq_ignore_ascii_case("ASCII");
    let retry = cfg.retry_count.clamp(1, 10);

    let encoded = if is_ascii {
        if !payload.is_ascii() {
            return Err("Dữ liệu RFID ASCII chỉ hỗ trợ ký tự ASCII chuẩn (0-127).".into());
        }
        payload.to_string()
    } else {
        let mut h = normalize_hex(payload)?;
        if h.is_empty() {
            return Err("Dữ liệu RFID HEX trống.".into());
        }
        let rem = h.len() % 4;
        if rem != 0 {
            for _ in 0..(4 - rem) {
                h.push('0');
            }
        }
        h
    };

    let access_pwd = if cfg.access_password.trim().is_empty() {
        None
    } else {
        let p = normalize_hex(&cfg.access_password)?;
        if p.len() != 8 {
            return Err("Access Password RFID phải gồm đúng 8 ký tự HEX.".into());
        }
        Some(p)
    };

    if cfg.lock_after_write {
        match &access_pwd {
            None => {
                return Err("Khóa chip RFID sau khi ghi yêu cầu Access Password khác 00000000.".into());
            }
            Some(p) if p == "00000000" => {
                return Err("Khóa chip RFID sau khi ghi yêu cầu Access Password khác 00000000.".into());
            }
            _ => {}
        }
    }

    let err_action = if cfg.on_error_action.eq_ignore_ascii_case("Pause") {
        "P"
    } else if cfg.on_error_action.eq_ignore_ascii_case("ErrorMode") {
        "E"
    } else {
        "N"
    };

    let mut lines: Vec<String> = Vec::with_capacity(4);
    if cfg.read_write_position_dots > 0
        || cfg.void_on_error_length_dots > 0
        || retry != 3
        || err_action != "N"
    {
        let pos = if cfg.read_write_position_dots > 0 {
            cfg.read_write_position_dots.to_string()
        } else {
            String::new()
        };
        let void_len = if cfg.void_on_error_length_dots > 0 {
            cfg.void_on_error_length_dots.to_string()
        } else {
            String::new()
        };
        lines.push(format!("^RS8,{pos},{void_len},{retry},{err_action}"));
    }

    if let Some(pwd) = &access_pwd {
        lines.push(format!("^RFW,H,0,2,1^FD{pwd}^FS"));
    }

    let bank_code = if is_user { "3" } else { "1" };
    let fmt_code = if is_ascii { "A" } else { "H" };
    let byte_len = if is_ascii {
        encoded.len()
    } else {
        encoded.len() / 2
    };
    if !is_user && cfg.word_offset <= 0 {
        lines.push(format!("^RFW,{fmt_code}^FD{encoded}^FS"));
    } else {
        let word_offset = cfg.word_offset.max(0);
        lines.push(format!(
            "^RFW,{fmt_code},{word_offset},{byte_len},{bank_code}^FD{encoded}^FS"
        ));
    }

    if cfg.lock_after_write {
        lines.push(if is_user {
            "^RL,U,L".into()
        } else {
            "^RL,E,L".into()
        });
    }

    Ok(lines.join("\r\n"))
}

#[tauri::command]
#[allow(clippy::too_many_arguments)]
fn build_zpl_from_rgba(
    width_dots: i32,
    height_dots: i32,
    offset_y_dots: i32,
    copies: i32,
    darkness: i32,
    print_speed: i32,
    rgba_base64: String,
    bmp_w: i32,
    bmp_h: i32,
    rfid_zpl: String,
) -> Result<String, String> {
    let buf = base64::engine::general_purpose::STANDARD
        .decode(rgba_base64)
        .map_err(|e| format!("Giải mã bitmap thất bại: {e}"))?;

    let w_dots = width_dots.max(16);
    let h_dots = height_dots.max(16);
    let pq = copies.max(1);
    let crop_top = (-offset_y_dots).max(0);
    let fo_y = offset_y_dots.max(0);

    let mut gfa = String::new();
    if bmp_w > 0 && bmp_h > crop_top {
        let w = bmp_w as usize;
        let h = (bmp_h - crop_top) as usize;
        let stride = w * 4;
        let bytes_per_row = (w + 7) / 8;
        let total_bytes = bytes_per_row * h;
        let mut hex = String::with_capacity(total_bytes * 2);
        const HEX_CHARS: &[u8; 16] = b"0123456789ABCDEF";

        for y in 0..h {
            let row_off = (y + crop_top as usize) * stride;
            for bx in 0..bytes_per_row {
                let mut byte_val: u8 = 0;
                let base_x = bx * 8;
                for bit in 0..8 {
                    let px = base_x + bit;
                    if px >= w {
                        break;
                    }
                    let idx = row_off + px * 4;
                    if idx + 3 < buf.len() {
                        let r = buf[idx] as u32;
                        let g = buf[idx + 1] as u32;
                        let b = buf[idx + 2] as u32;
                        let a = buf[idx + 3] as u32;
                        let luma = (r * 299 + g * 587 + b * 114) / 1000;
                        if a > 128 && luma < 210 {
                            byte_val |= 1u8 << (7 - bit);
                        }
                    }
                }
                hex.push(HEX_CHARS[(byte_val >> 4) as usize] as char);
                hex.push(HEX_CHARS[(byte_val & 0x0F) as usize] as char);
            }
        }
        gfa = format!("^GFA,{total_bytes},{total_bytes},{bytes_per_row},{hex}");
    }

    let mut zpl = String::with_capacity(gfa.len() + rfid_zpl.len() + 160);
    if (1..=30).contains(&darkness) {
        zpl.push_str(&format!("~SD{darkness:02}\r\n"));
    }
    zpl.push_str("^XA\r\n");
    if (1..=14).contains(&print_speed) {
        zpl.push_str(&format!("^PR{print_speed}\r\n"));
    }
    zpl.push_str("^CI28\r\n");
    zpl.push_str("^LH0,0\r\n");
    zpl.push_str(&format!("^PW{w_dots}\r\n"));
    zpl.push_str(&format!("^LL{h_dots}\r\n"));
    if !rfid_zpl.trim().is_empty() {
        zpl.push_str(rfid_zpl.trim());
        zpl.push_str("\r\n");
    }
    if !gfa.is_empty() {
        zpl.push_str(&format!("^FO0,{fo_y}{gfa}^FS\r\n"));
    }
    zpl.push_str(&format!("^PQ{pq},0,1,Y\r\n"));
    zpl.push_str("^XZ\r\n");
    Ok(zpl)
}

fn parse_host_port(raw: &str) -> (String, Option<u16>) {
    let s = raw.trim();
    if let Some(pos) = s.rfind(':') {
        if let Ok(p) = s[pos + 1..].trim().parse::<u16>() {
            return (s[..pos].trim().to_string(), Some(p));
        }
    }
    (s.to_string(), None)
}

fn try_connect_addr(host: &str, port: u16, timeout_ms: u64) -> Option<SocketAddr> {
    let addrs = format!("{host}:{port}").to_socket_addrs().ok()?;
    for addr in addrs {
        if TcpStream::connect_timeout(&addr, Duration::from_millis(timeout_ms)).is_ok() {
            return Some(addr);
        }
    }
    None
}

fn resolve_print_port(raw_host: &str) -> Result<(String, u16), String> {
    let (host, explicit) = parse_host_port(raw_host);
    if host.is_empty() {
        return Err("Vui lòng nhập địa chỉ IP máy in.".into());
    }
    if let Some(p) = explicit {
        return Ok((host, p));
    }
    for port in [9100u16, 9101, 4000, 6101, 9000] {
        if try_connect_addr(&host, port, 700).is_some() {
            return Ok((host, port));
        }
    }
    Err(format!(
        "Không tìm thấy cổng in mở trên {host} (đã thử 9100, 9101, 4000, 6101, 9000)."
    ))
}

#[tauri::command]
fn test_tcp_printer(host: String, command_language: Option<String>) -> Result<String, String> {
    let (clean_host, port) = resolve_print_port(&host)?;
    let addr = try_connect_addr(&clean_host, port, 2500)
        .ok_or_else(|| format!("Không thể kết nối tới {clean_host}:{port}"))?;
    let mut stream = TcpStream::connect_timeout(&addr, Duration::from_millis(2500))
        .map_err(|e| format!("Lỗi kết nối TCP: {e}"))?;
    let lang = command_language
        .unwrap_or_else(|| "ZPL".to_string())
        .trim()
        .to_uppercase();
    let info = if lang == "ZPL" {
        let _ = stream.set_read_timeout(Some(Duration::from_millis(800)));
        let _ = stream.set_write_timeout(Some(Duration::from_millis(1500)));
        let _ = stream.write_all(b"~HI\r\n");
        let _ = stream.flush();
        let mut buf = [0u8; 256];
        match stream.read(&mut buf) {
            Ok(n) if n > 0 => {
                let s = String::from_utf8_lossy(&buf[..n]).trim().to_string();
                if s.is_empty() {
                    String::new()
                } else {
                    format!(" | Phản hồi: {s}")
                }
            }
            _ => String::new(),
        }
    } else {
        String::new()
    };
    Ok(format!(
        "Kết nối thành công tới {clean_host}:{port} ({lang}){info}"
    ))
}

#[tauri::command]
fn send_zpl_tcp(host: String, zpl: String) -> Result<String, String> {
    send_bytes_tcp(&host, zpl.as_bytes())
}

#[tauri::command]
fn send_raw_tcp(host: String, data_base64: String) -> Result<String, String> {
    let bytes = base64::engine::general_purpose::STANDARD
        .decode(data_base64)
        .map_err(|e| format!("Lỗi giải mã dữ liệu in: {e}"))?;
    send_bytes_tcp(&host, &bytes)
}

fn send_bytes_tcp(host: &str, bytes: &[u8]) -> Result<String, String> {
    let (clean_host, port) = resolve_print_port(host)?;
    let addr = try_connect_addr(&clean_host, port, 3000)
        .ok_or_else(|| format!("Không thể kết nối tới {clean_host}:{port}"))?;
    let mut stream = TcpStream::connect_timeout(&addr, Duration::from_millis(3000))
        .map_err(|e| format!("Lỗi kết nối TCP: {e}"))?;
    let _ = stream.set_write_timeout(Some(Duration::from_secs(10)));
    stream
        .write_all(bytes)
        .map_err(|e| format!("Lỗi gửi dữ liệu in: {e}"))?;
    stream
        .flush()
        .map_err(|e| format!("Lỗi flush socket: {e}"))?;
    Ok(format!("Đã gửi lệnh in tới {clean_host}:{port}"))
}

#[tauri::command]
fn list_cups_printers() -> Vec<String> {
    let out = Command::new("lpstat").arg("-p").output();
    let mut printers = Vec::new();
    if let Ok(o) = out {
        let stdout = String::from_utf8_lossy(&o.stdout);
        for line in stdout.lines() {
            let parts: Vec<&str> = line.split_whitespace().collect();
            if parts.len() >= 2 && (parts[0] == "printer" || parts[0] == "máy") {
                printers.push(parts[1].to_string());
            }
        }
    }
    printers
}

#[tauri::command]
fn send_zpl_cups(printer_name: String, zpl: String) -> Result<String, String> {
    send_bytes_cups(&printer_name, zpl.as_bytes())
}

#[tauri::command]
fn send_raw_cups(printer_name: String, data_base64: String) -> Result<String, String> {
    let bytes = base64::engine::general_purpose::STANDARD
        .decode(data_base64)
        .map_err(|e| format!("Lỗi giải mã dữ liệu in: {e}"))?;
    send_bytes_cups(&printer_name, &bytes)
}

fn send_bytes_cups(printer_name: &str, bytes: &[u8]) -> Result<String, String> {
    if printer_name.trim().is_empty() {
        return Err("Vui lòng chọn máy in macOS (CUPS).".into());
    }
    let mut child = Command::new("lp")
        .arg("-d")
        .arg(printer_name.trim())
        .arg("-o")
        .arg("raw")
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()
        .map_err(|e| format!("Không thể chạy lệnh lp (CUPS): {e}"))?;

    if let Some(mut stdin) = child.stdin.take() {
        stdin
            .write_all(bytes)
            .map_err(|e| format!("Lỗi ghi dữ liệu vào CUPS: {e}"))?;
    }
    let output = child
        .wait_with_output()
        .map_err(|e| format!("Lỗi chờ tiến trình lp: {e}"))?;
    if !output.status.success() {
        let err = String::from_utf8_lossy(&output.stderr).trim().to_string();
        return Err(format!("CUPS từ chối lệnh in: {err}"));
    }
    Ok(format!("Đã gửi lệnh in RAW tới máy in {printer_name}"))
}

fn data_dir(app: &tauri::AppHandle) -> Result<PathBuf, String> {
    let dir = app
        .path()
        .app_data_dir()
        .map_err(|e| e.to_string())?;
    fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    Ok(dir)
}

#[tauri::command]
fn read_store_file(app: tauri::AppHandle, filename: String) -> Result<Option<String>, String> {
    let safe = filename.replace(['/', '\\', '.'], "_");
    let path = data_dir(&app)?.join(format!("{safe}.json"));
    if !path.exists() {
        return Ok(None);
    }
    let content = fs::read_to_string(path).map_err(|e| e.to_string())?;
    Ok(Some(content))
}

#[tauri::command]
fn write_store_file(app: tauri::AppHandle, filename: String, content: String) -> Result<(), String> {
    let safe = filename.replace(['/', '\\', '.'], "_");
    let path = data_dir(&app)?.join(format!("{safe}.json"));
    fs::write(path, content).map_err(|e| e.to_string())
}

#[tauri::command]
fn resolve_template_text(template: String, record: HashMap<String, String>, index: i32) -> String {
    if template.is_empty() {
        return String::new();
    }
    let mut lower_map: HashMap<String, String> = HashMap::new();
    for (k, v) in record {
        lower_map.insert(k.to_lowercase(), v);
    }
    let lookup = |raw_key: &str| -> String {
        let key = raw_key.trim().trim_start_matches('@').trim().to_lowercase();
        if key == "index" {
            return (index + 1).to_string();
        }
        if let Some(v) = lower_map.get(&key) {
            if !v.is_empty() {
                return v.clone();
            }
        }
        if key == "barcode" {
            if let Some(sku) = lower_map.get("sku") {
                if !sku.is_empty() {
                    return sku.clone();
                }
            }
        }
        String::new()
    };

    if template.starts_with('@') && !template.contains("{{") {
        return lookup(&template);
    }

    let mut out = String::with_capacity(template.len());
    let bytes = template.as_bytes();
    let mut i = 0;
    while i < bytes.len() {
        if i + 1 < bytes.len() && bytes[i] == b'{' && bytes[i + 1] == b'{' {
            if let Some(rel_end) = template[i + 2..].find("}}") {
                let key = &template[i + 2..i + 2 + rel_end];
                out.push_str(&lookup(key));
                i = i + 2 + rel_end + 2;
                continue;
            }
        }
        if let Some(ch) = template[i..].chars().next() {
            out.push(ch);
            i += ch.len_utf8();
        } else {
            break;
        }
    }
    out
}

#[derive(Serialize)]
struct MachineInfo {
    hardware_uuid: String,
    machine_name: String,
    os_info: String,
    cpu_count: usize,
}

#[tauri::command]
fn get_machine_info() -> MachineInfo {
    let mut hardware_uuid = String::new();
    #[cfg(target_os = "macos")]
    {
        if let Ok(out) = Command::new("ioreg")
            .args(["-rd1", "-c", "IOPlatformExpertDevice"])
            .output()
        {
            let text = String::from_utf8_lossy(&out.stdout);
            for line in text.lines() {
                if line.contains("IOPlatformUUID") {
                    if let Some(eq) = line.split('=').nth(1) {
                        let cleaned = eq.trim().trim_matches('"').trim().to_uppercase();
                        if !cleaned.is_empty() {
                            hardware_uuid = cleaned;
                            break;
                        }
                    }
                }
            }
        }
    }
    let machine_name = Command::new("hostname")
        .output()
        .ok()
        .map(|o| String::from_utf8_lossy(&o.stdout).trim().to_string())
        .filter(|s| !s.is_empty())
        .unwrap_or_else(|| "MAC-DESKTOP".to_string());
    if hardware_uuid.is_empty() {
        hardware_uuid = machine_name.to_uppercase();
    }
    let os_info = format!("{} {}", std::env::consts::OS, std::env::consts::ARCH);
    let cpu_count = std::thread::available_parallelism()
        .map(|n| n.get())
        .unwrap_or(4);
    MachineInfo {
        hardware_uuid,
        machine_name,
        os_info,
        cpu_count,
    }
}

#[tauri::command]
fn rfid_list_ports() -> Vec<SerialPortInfo> {
    rfid_serial::enumerate_serial_ports()
}

#[tauri::command]
fn rfid_get_status(state: tauri::State<'_, RfidSerialState>) -> RfidStatus {
    state.get_status()
}

#[tauri::command]
fn rfid_apply_config(
    app: tauri::AppHandle,
    state: tauri::State<'_, RfidSerialState>,
    reader_port: String,
    scanner_port: String,
    power_dbm: u8,
    rssi_filter: i32,
    beep: bool,
) -> RfidStatus {
    state.apply_config(app, reader_port, scanner_port, power_dbm, rssi_filter, beep)
}

#[tauri::command]
fn rfid_stop(app: tauri::AppHandle, state: tauri::State<'_, RfidSerialState>) -> RfidStatus {
    state.stop_all(&app)
}

pub fn run() {
    tauri::Builder::default()
        .manage(RfidSerialState::default())
        .plugin(tauri_plugin_dialog::init())
        .plugin(tauri_plugin_fs::init())
        .invoke_handler(tauri::generate_handler![
            api_request,
            encode_code128,
            generate_auto_epc24,
            build_rfid_zpl,
            build_zpl_from_rgba,
            test_tcp_printer,
            send_zpl_tcp,
            send_raw_tcp,
            list_cups_printers,
            send_zpl_cups,
            send_raw_cups,
            read_store_file,
            write_store_file,
            resolve_template_text,
            get_machine_info,
            rfid_list_ports,
            rfid_get_status,
            rfid_apply_config,
            rfid_stop
        ])
        .run(tauri::generate_context!())
        .expect("error while running tauri application");
}
