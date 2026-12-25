#![allow(unsafe_code)]

use std::collections::HashMap;
use std::ffi::{CStr, CString, c_char};
use std::slice;

use serde::Deserialize;
use serde_json::{Value, json};

use crate::labels::{
    CounterSequenceMethod, CounterSequenceSettings, CounterUnderflowBehavior, format_counter,
};
use crate::licensing::{
    activate_native_license_v2, clear_native_license, get_native_license_flags,
    is_native_license_active, is_native_print_allowed,
};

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

fn read_c_str(ptr: *const c_char) -> String {
    if ptr.is_null() {
        return String::new();
    }
    unsafe { CStr::from_ptr(ptr) }
        .to_string_lossy()
        .into_owned()
}

fn into_c_str(s: String) -> *mut c_char {
    let clean = s.replace('\0', "");
    CString::new(clean)
        .unwrap_or_else(|_| CString::new("").unwrap())
        .into_raw()
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn printcore_free_str(ptr: *mut c_char) {
    if !ptr.is_null() {
        unsafe {
            let _ = CString::from_raw(ptr);
        }
    }
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_version() -> *mut c_char {
    into_c_str(format!("print-core-rs {}", env!("CARGO_PKG_VERSION")))
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_format_counter(
    pad_length: i32,
    method: i32,
    lowercase: i32,
    preserve_width: i32,
    value: i64,
) -> *mut c_char {
    let m = match method {
        1 => CounterSequenceMethod::Alphabetic,
        2 => CounterSequenceMethod::Alphanumeric,
        _ => CounterSequenceMethod::Numeric,
    };
    let settings = CounterSequenceSettings {
        pad_length: pad_length.max(0),
        method: m,
        lowercase: lowercase != 0,
        preserve_width: preserve_width != 0,
        every: 1,
        reset_after: 0,
        underflow: CounterUnderflowBehavior::Stop,
    };
    into_c_str(format_counter(settings, value))
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_resolve_template(
    template: *const c_char,
    record_json: *const c_char,
    index: i32,
    date_str: *const c_char,
    time_str: *const c_char,
) -> *mut c_char {
    let tpl = read_c_str(template);
    if tpl.is_empty() {
        return into_c_str(String::new());
    }
    let rec_str = read_c_str(record_json);
    let date_val = read_c_str(date_str);
    let time_val = read_c_str(time_str);

    let mut map: HashMap<String, String> = HashMap::new();
    if !rec_str.is_empty() {
        if let Ok(Value::Object(obj)) = serde_json::from_str::<Value>(&rec_str) {
            for (k, v) in obj {
                let s = match v {
                    Value::String(sv) => sv,
                    Value::Null => String::new(),
                    other => other.to_string(),
                };
                map.insert(k.to_lowercase(), s);
            }
        }
    }

    let lookup = |raw_key: &str| -> String {
        let key = raw_key.trim().trim_start_matches('@').trim().to_lowercase();
        if key == "date" {
            return date_val.clone();
        }
        if key == "time" {
            return time_val.clone();
        }
        if key == "index" {
            return (index + 1).to_string();
        }
        if let Some(val) = map.get(&key) {
            if !val.is_empty() {
                return val.clone();
            }
        }
        if key == "barcode" {
            if let Some(sku) = map.get("sku") {
                if !sku.is_empty() {
                    return sku.clone();
                }
            }
        }
        String::new()
    };

    if tpl.starts_with('@') && !tpl.contains("{{") {
        return into_c_str(lookup(&tpl));
    }

    let mut out = String::with_capacity(tpl.len());
    let bytes = tpl.as_bytes();
    let mut i = 0;
    while i < bytes.len() {
        if i + 1 < bytes.len() && bytes[i] == b'{' && bytes[i + 1] == b'{' {
            if let Some(rel_end) = tpl[i + 2..].find("}}") {
                let key = &tpl[i + 2..i + 2 + rel_end];
                out.push_str(&lookup(key));
                i = i + 2 + rel_end + 2;
                continue;
            }
        }
        if let Some(ch) = tpl[i..].chars().next() {
            out.push(ch);
            i += ch.len_utf8();
        } else {
            break;
        }
    }

    into_c_str(out)
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_encode_code128(text: *const c_char) -> *mut c_char {
    let input = read_c_str(text);
    if input.is_empty() {
        return into_c_str(String::new());
    }
    let mut codes: Vec<usize> = Vec::with_capacity(input.len() + 3);
    codes.push(104);
    let mut checksum: usize = 104;
    let mut pos: usize = 1;
    for ch in input.chars() {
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
    into_c_str(modules)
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

fn build_rfid_zpl_inner(cfg: &RfidConfigInput, raw_payload: &str) -> Result<String, String> {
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
    let word_offset = if !is_user && cfg.word_offset <= 0 {
        2
    } else {
        cfg.word_offset.max(0)
    };
    lines.push(format!(
        "^RFW,{fmt_code},{word_offset},{byte_len},{bank_code}^FD{encoded}^FS"
    ));

    if cfg.lock_after_write {
        lines.push(if is_user {
            "^RL,U,L".into()
        } else {
            "^RL,E,L".into()
        });
    }

    Ok(lines.join("\r\n"))
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_verify_license_v2(
    cert_json: *const c_char,
    expected_machine_id: *const c_char,
    expected_product_code: *const c_char,
    now_unix_secs: i64,
) -> *mut c_char {
    let cert_str = read_c_str(cert_json);
    let mid = read_c_str(expected_machine_id);
    let prod = read_c_str(expected_product_code);
    let out = match activate_native_license_v2(&cert_str, &mid, &prod, now_unix_secs) {
        Ok(()) => json!({ "ok": true }),
        Err(err) => json!({ "error": err }),
    };
    into_c_str(out.to_string())
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_clear_license() {
    clear_native_license();
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_is_license_active() -> i32 {
    if is_native_license_active() { 1 } else { 0 }
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_get_license_flags() -> i32 {
    get_native_license_flags() as i32
}

#[unsafe(no_mangle)]
pub extern "C" fn printcore_build_rfid_zpl(
    config_json: *const c_char,
    raw_payload: *const c_char,
) -> *mut c_char {
    if !is_native_print_allowed() {
        return into_c_str(json!({ "error": "Gói bản quyền hiện tại không bao gồm tính năng In tem & Ghi chip RFID." }).to_string());
    }
    let cfg_str = read_c_str(config_json);
    let payload = read_c_str(raw_payload);
    let out = match serde_json::from_str::<RfidConfigInput>(&cfg_str) {
        Ok(cfg) => match build_rfid_zpl_inner(&cfg, &payload) {
            Ok(zpl) => json!({ "ok": zpl }),
            Err(err) => json!({ "error": err }),
        },
        Err(e) => json!({ "error": format!("Cấu hình RFID không hợp lệ: {e}") }),
    };
    into_c_str(out.to_string())
}

#[unsafe(no_mangle)]
pub unsafe extern "C" fn printcore_build_zpl_from_bgra(
    width_dots: i32,
    height_dots: i32,
    offset_y_dots: i32,
    copies: i32,
    bgra_ptr: *const u8,
    bgra_len: i32,
    bmp_w: i32,
    bmp_h: i32,
    stride: i32,
    rfid_zpl: *const c_char,
) -> *mut c_char {
    if !is_native_print_allowed() {
        return into_c_str("ERR:UNLICENSED".to_string());
    }
    let _w_dots = width_dots.max(16);
    let h_dots = height_dots.max(16);
    let pq = copies.max(1);
    let crop_top = (-offset_y_dots).max(0);
    let fo_y = offset_y_dots.max(0);
    let rfid = read_c_str(rfid_zpl);

    let mut gfa = String::new();
    if !bgra_ptr.is_null() && bgra_len > 0 && bmp_w > 0 && bmp_h > crop_top && stride > 0 {
        let buf = unsafe { slice::from_raw_parts(bgra_ptr, bgra_len as usize) };
        let w = bmp_w as usize;
        let h = (bmp_h - crop_top) as usize;
        let st = stride as usize;
        let bytes_per_row = (w + 7) / 8;
        let total_bytes = bytes_per_row * h;
        let mut hex = String::with_capacity(total_bytes * 2);
        const HEX_CHARS: &[u8; 16] = b"0123456789ABCDEF";

        for y in 0..h {
            let row_off = (y + crop_top as usize) * st;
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
                        let b = buf[idx] as u32;
                        let g = buf[idx + 1] as u32;
                        let r = buf[idx + 2] as u32;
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

    let mut zpl = String::with_capacity(gfa.len() + rfid.len() + 128);
    zpl.push_str("^XA\r\n");
    zpl.push_str("^CI28\r\n");
    zpl.push_str("^LH0,0\r\n");
    zpl.push_str(&format!("^LL{h_dots}\r\n"));
    if !rfid.trim().is_empty() {
        zpl.push_str(rfid.trim());
        zpl.push_str("\r\n");
    }
    if !gfa.is_empty() {
        zpl.push_str(&format!("^FO0,{fo_y}{gfa}^FS\r\n"));
    }
    zpl.push_str(&format!("^PQ{pq},0,1,Y\r\n"));
    zpl.push_str("^XZ\r\n");

    into_c_str(zpl)
}
