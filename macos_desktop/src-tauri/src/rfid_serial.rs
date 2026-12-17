use serde::{Deserialize, Serialize};
use serialport::{DataBits, FlowControl, Parity, SerialPortType, StopBits};
use std::collections::HashMap;
use std::io::{Read, Write};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;
use std::time::{Duration, Instant};
use tauri::{AppHandle, Emitter};

#[derive(Clone, Serialize, Deserialize)]
pub struct SerialPortInfo {
    pub port_name: String,
    pub description: String,
}

#[derive(Clone, Serialize, Deserialize, Default)]
pub struct RfidStatus {
    pub reader_connected: bool,
    pub reader_port: String,
    pub scanner_connected: bool,
    pub scanner_port: String,
    pub power_dbm: u8,
    pub rssi_filter: i32,
    pub beep: bool,
    pub message: String,
}

#[derive(Clone, Serialize)]
pub struct RfidTagEvent {
    pub epc: String,
    pub rssi: i32,
    pub source: String,
}

pub struct RfidSerialState {
    reader_stop: Arc<AtomicBool>,
    scanner_stop: Arc<AtomicBool>,
    status: Arc<Mutex<RfidStatus>>,
    recent: Arc<Mutex<HashMap<String, Instant>>>,
}

impl Default for RfidSerialState {
    fn default() -> Self {
        Self {
            reader_stop: Arc::new(AtomicBool::new(true)),
            scanner_stop: Arc::new(AtomicBool::new(true)),
            status: Arc::new(Mutex::new(RfidStatus {
                power_dbm: 30,
                beep: true,
                ..Default::default()
            })),
            recent: Arc::new(Mutex::new(HashMap::new())),
        }
    }
}

pub fn enumerate_serial_ports() -> Vec<SerialPortInfo> {
    let mut out = Vec::new();
    let ports = match serialport::available_ports() {
        Ok(p) => p,
        Err(_) => return out,
    };

    for p in ports {
        let name = p.port_name;
        let lower = name.to_lowercase();
        if lower.starts_with("/dev/tty.") {
            continue;
        }
        if lower.contains("bluetooth") || lower.contains("debug-console") || lower == "com1" {
            continue;
        }
        let desc = match p.port_type {
            SerialPortType::UsbPort(info) => {
                let prod = info.product.unwrap_or_default();
                let mfg = info.manufacturer.unwrap_or_default();
                if !prod.is_empty() {
                    format!("{prod} ({:04X}:{:04X})", info.vid, info.pid)
                } else if !mfg.is_empty() {
                    format!("{mfg} ({:04X}:{:04X})", info.vid, info.pid)
                } else {
                    format!("USB Serial ({:04X}:{:04X})", info.vid, info.pid)
                }
            }
            SerialPortType::BluetoothPort => continue,
            _ => "Serial COM".to_string(),
        };
        out.push(SerialPortInfo {
            port_name: name,
            description: desc,
        });
    }

    out.sort_by(|a, b| a.port_name.cmp(&b.port_name));
    out
}

fn build_chainway_frame(cmd: u8, payload: &[u8]) -> Vec<u8> {
    let total_len = (8 + payload.len()) as u16;
    let len_hi = ((total_len >> 8) & 0xFF) as u8;
    let len_lo = (total_len & 0xFF) as u8;
    let mut frame = Vec::with_capacity(total_len as usize);
    frame.push(0xA5);
    frame.push(0x5A);
    frame.push(len_hi);
    frame.push(len_lo);
    frame.push(cmd);
    frame.extend_from_slice(payload);
    let mut xor: u8 = 0;
    for &b in &frame[2..] {
        xor ^= b;
    }
    frame.push(xor);
    frame.push(0x0D);
    frame.push(0x0A);
    frame
}

fn open_serial(port_name: &str, baud: u32, timeout_ms: u64) -> Result<Box<dyn serialport::SerialPort>, String> {
    serialport::new(port_name, baud)
        .data_bits(DataBits::Eight)
        .parity(Parity::None)
        .stop_bits(StopBits::One)
        .flow_control(FlowControl::None)
        .timeout(Duration::from_millis(timeout_ms))
        .open()
        .map_err(|e| e.to_string())
}

fn probe_chainway_port(port_name: &str) -> Result<Box<dyn serialport::SerialPort>, String> {
    let mut port = open_serial(port_name, 115200, 120)?;
    let _ = port.clear(serialport::ClearBuffer::Input);
    let cmd = build_chainway_frame(0x00, &[]);
    port.write_all(&cmd).map_err(|e| e.to_string())?;
    let _ = port.flush();

    let mut acc = Vec::with_capacity(128);
    let mut tmp = [0u8; 128];
    let deadline = Instant::now() + Duration::from_millis(380);
    while Instant::now() < deadline {
        match port.read(&mut tmp) {
            Ok(n) if n > 0 => {
                acc.extend_from_slice(&tmp[..n]);
                if acc.windows(2).any(|w| w == [0xA5, 0x5A]) && acc.len() >= 8 {
                    return Ok(port);
                }
            }
            _ => {}
        }
    }
    Err(format!("Không nhận phản hồi Chainway UHF từ {port_name}"))
}

fn emit_tag(app: &AppHandle, recent: &Arc<Mutex<HashMap<String, Instant>>>, epc: String, rssi: i32, source: &str) {
    let clean = epc.trim().to_uppercase();
    if clean.len() < 4 {
        return;
    }
    let now = Instant::now();
    if let Ok(mut map) = recent.lock() {
        if let Some(&prev) = map.get(&clean) {
            if now.duration_since(prev) < Duration::from_millis(160) {
                return;
            }
        }
        map.insert(clean.clone(), now);
        if map.len() > 2048 {
            map.retain(|_, t| now.duration_since(*t) < Duration::from_secs(5));
        }
    }
    let _ = app.emit(
        "rfid-tag",
        RfidTagEvent {
            epc: clean,
            rssi,
            source: source.to_string(),
        },
    );
}

fn parse_chainway_frames(
    buf: &mut Vec<u8>,
    rssi_filter: i32,
    app: &AppHandle,
    recent: &Arc<Mutex<HashMap<String, Instant>>>,
) {
    loop {
        let Some(pos) = buf.windows(2).position(|w| w == [0xA5, 0x5A]) else {
            if buf.len() > 1 {
                let keep = buf[buf.len() - 1];
                buf.clear();
                buf.push(keep);
            }
            break;
        };
        if pos > 0 {
            buf.drain(..pos);
        }
        if buf.len() < 8 {
            break;
        }
        let frame_len = (((buf[2] as usize) << 8) | (buf[3] as usize)).max(8);
        if frame_len > 512 {
            buf.drain(..2);
            continue;
        }
        if buf.len() < frame_len {
            break;
        }
        let frame: Vec<u8> = buf.drain(..frame_len).collect();
        if frame[frame_len - 2] != 0x0D || frame[frame_len - 1] != 0x0A {
            continue;
        }
        let cmd = frame[4];
        if cmd != 0x83 || frame_len < 12 {
            continue;
        }
        let payload = &frame[5..frame_len - 3];
        if payload.len() < 4 {
            continue;
        }
        let epc_words = ((payload[0] >> 3) & 0x1F) as usize;
        let epc_bytes = epc_words * 2;
        if epc_bytes < 2 || 2 + epc_bytes > payload.len() {
            continue;
        }
        let epc_slice = &payload[2..2 + epc_bytes];
        let mut rssi_dbm = 0i32;
        if payload.len() >= 2 + epc_bytes + 2 {
            let rssi_pos = payload.len().saturating_sub(3);
            if rssi_pos + 1 < payload.len() && rssi_pos >= 2 + epc_bytes {
                let raw16 = i16::from_be_bytes([payload[rssi_pos], payload[rssi_pos + 1]]) as i32;
                rssi_dbm = raw16 / 10;
            }
        }
        if rssi_filter > 0 && rssi_dbm < 0 && rssi_dbm < -rssi_filter {
            continue;
        }
        let mut hex = String::with_capacity(epc_bytes * 2);
        for b in epc_slice {
            use std::fmt::Write as _;
            let _ = write!(&mut hex, "{b:02X}");
        }
        emit_tag(app, recent, hex, rssi_dbm, "reader");
    }
}

fn extract_scanner_tags(buf: &[u8]) -> Vec<String> {
    let mut results = Vec::new();
    if buf.is_empty() {
        return results;
    }

    let starts_binary = matches!(buf[0], 0xBB | 0xE2 | 0xCF | 0xA0);
    let all_ascii = !starts_binary
        && buf
            .iter()
            .all(|&b| (0x20..=0x7E).contains(&b) || matches!(b, 0x0D | 0x0A | 0x09 | 0x00 | 0x02 | 0x03));

    if all_ascii {
        let mut text = String::with_capacity(buf.len());
        for &b in buf {
            if matches!(b, 0x00 | 0x02 | 0x03) {
                text.push('\n');
            } else {
                text.push(b as char);
            }
        }
        for line in text.split(['\r', '\n']) {
            let clean = line.trim().to_uppercase();
            if clean.len() >= 4 && !results.contains(&clean) {
                results.push(clean);
            }
        }
        if !results.is_empty() {
            return results;
        }
    }

    let mut i = 0;
    while i + 7 < buf.len() {
        if buf[i] == 0xBB {
            let pl_len = ((buf[i + 3] as usize) << 8) | (buf[i + 4] as usize);
            let end = i + 5 + pl_len + 1;
            if pl_len >= 4 && end < buf.len() && buf[end] == 0x7E {
                let (start, len) = if buf[i + 2] == 0x22 && pl_len >= 5 {
                    (i + 8, pl_len - 5)
                } else {
                    (i + 5, pl_len)
                };
                if len >= 4 && start + len <= buf.len() {
                    let mut hex = String::with_capacity(len * 2);
                    for b in &buf[start..start + len] {
                        use std::fmt::Write as _;
                        let _ = write!(&mut hex, "{b:02X}");
                    }
                    if !results.contains(&hex) {
                        results.push(hex);
                    }
                    i = end + 1;
                    continue;
                }
            }
        }
        i += 1;
    }

    if results.is_empty() && buf.len() >= 12 {
        let mut j = 0;
        while j + 12 <= buf.len() {
            if buf[j] == 0xE2 {
                let mut hex = String::with_capacity(24);
                for b in &buf[j..j + 12] {
                    use std::fmt::Write as _;
                    let _ = write!(&mut hex, "{b:02X}");
                }
                if !results.contains(&hex) {
                    results.push(hex);
                }
                j += 12;
                continue;
            }
            j += 1;
        }
    }

    results
}

fn push_status(app: &AppHandle, status_arc: &Arc<Mutex<RfidStatus>>) {
    if let Ok(st) = status_arc.lock() {
        let _ = app.emit("rfid-status", st.clone());
    }
}

impl RfidSerialState {
    pub fn get_status(&self) -> RfidStatus {
        self.status.lock().map(|s| s.clone()).unwrap_or_default()
    }

    pub fn stop_all(&self, app: &AppHandle) -> RfidStatus {
        self.reader_stop.store(true, Ordering::SeqCst);
        self.scanner_stop.store(true, Ordering::SeqCst);
        if let Ok(mut st) = self.status.lock() {
            st.reader_connected = false;
            st.reader_port.clear();
            st.scanner_connected = false;
            st.scanner_port.clear();
            st.message = "Đã ngắt kết nối thiết bị RFID.".to_string();
        }
        push_status(app, &self.status);
        self.get_status()
    }

    pub fn apply_config(
        &self,
        app: AppHandle,
        reader_port: String,
        scanner_port: String,
        power_dbm: u8,
        rssi_filter: i32,
        beep: bool,
    ) -> RfidStatus {
        self.reader_stop.store(true, Ordering::SeqCst);
        self.scanner_stop.store(true, Ordering::SeqCst);
        thread::sleep(Duration::from_millis(80));

        let power = power_dbm.clamp(5, 30);
        let rssi = rssi_filter.clamp(0, 100);
        let r_target = reader_port.trim().to_string();
        let s_target = scanner_port.trim().to_string();

        if let Ok(mut st) = self.status.lock() {
            st.reader_connected = false;
            st.reader_port.clear();
            st.scanner_connected = false;
            st.scanner_port.clear();
            st.power_dbm = power;
            st.rssi_filter = rssi;
            st.beep = beep;
            st.message = "Đang kết nối thiết bị Serial...".to_string();
        }

        let available = enumerate_serial_ports();
        let mut used_reader_port = String::new();

        if !r_target.eq_ignore_ascii_case("NONE") {
            let candidates: Vec<String> = if r_target.is_empty() || r_target.eq_ignore_ascii_case("AUTO") {
                available.iter().map(|p| p.port_name.clone()).collect()
            } else {
                vec![r_target.clone()]
            };

            for cand in candidates {
                if let Ok(mut port) = probe_chainway_port(&cand) {
                    let p100 = (power as u16) * 100;
                    let p_hi = ((p100 >> 8) & 0xFF) as u8;
                    let p_lo = (p100 & 0xFF) as u8;
                    let _ = port.write_all(&build_chainway_frame(0x10, &[0x02, 0x01, p_hi, p_lo, p_hi, p_lo]));
                    let _ = port.write_all(&build_chainway_frame(0xA1, &[0x07, if beep { 1 } else { 0 }]));
                    let _ = port.write_all(&build_chainway_frame(0x82, &[0x00, 0x00]));
                    let _ = port.flush();

                    used_reader_port = cand.clone();
                    let stop_flag = Arc::new(AtomicBool::new(false));
                    let old_stop = &self.reader_stop;
                    old_stop.store(true, Ordering::SeqCst);

                    if let Ok(mut st) = self.status.lock() {
                        st.reader_connected = true;
                        st.reader_port = cand.clone();
                        st.message = format!("Đã kết nối bàn đọc RFID ({cand})");
                    }

                    let app_clone = app.clone();
                    let status_clone = Arc::clone(&self.status);
                    let recent_clone = Arc::clone(&self.recent);
                    let shared_stop = Arc::clone(&self.reader_stop);
                    shared_stop.store(false, Ordering::SeqCst);
                    let _ = stop_flag;

                    thread::spawn(move || {
                        let mut acc = Vec::with_capacity(512);
                        let mut tmp = [0u8; 256];
                        while !shared_stop.load(Ordering::Relaxed) {
                            match port.read(&mut tmp) {
                                Ok(n) if n > 0 => {
                                    acc.extend_from_slice(&tmp[..n]);
                                    parse_chainway_frames(&mut acc, rssi, &app_clone, &recent_clone);
                                }
                                Ok(_) => {}
                                Err(ref e) if e.kind() == std::io::ErrorKind::TimedOut => {}
                                Err(_) => break,
                            }
                        }
                        let _ = port.write_all(&build_chainway_frame(0x8C, &[]));
                        let _ = port.flush();
                        if let Ok(mut st) = status_clone.lock() {
                            if st.reader_port == cand {
                                st.reader_connected = false;
                                st.reader_port.clear();
                            }
                        }
                        push_status(&app_clone, &status_clone);
                    });
                    break;
                }
            }
        }

        if !s_target.eq_ignore_ascii_case("NONE") {
            let candidates: Vec<String> = if s_target.is_empty() || s_target.eq_ignore_ascii_case("AUTO") {
                available
                    .iter()
                    .map(|p| p.port_name.clone())
                    .filter(|p| p != &used_reader_port)
                    .collect()
            } else if s_target != used_reader_port {
                vec![s_target.clone()]
            } else {
                Vec::new()
            };

            for cand in candidates {
                let mut opened = None;
                for baud in [115200u32, 9600u32, 57600u32] {
                    if let Ok(p) = open_serial(&cand, baud, 40) {
                        opened = Some(p);
                        break;
                    }
                }
                if let Some(mut port) = opened {
                    if let Ok(mut st) = self.status.lock() {
                        st.scanner_connected = true;
                        st.scanner_port = cand.clone();
                        if !st.reader_connected {
                            st.message = format!("Đã kết nối máy quét COM ({cand})");
                        }
                    }
                    let app_clone = app.clone();
                    let status_clone = Arc::clone(&self.status);
                    let recent_clone = Arc::clone(&self.recent);
                    let shared_stop = Arc::clone(&self.scanner_stop);
                    shared_stop.store(false, Ordering::SeqCst);

                    thread::spawn(move || {
                        let mut pending = Vec::with_capacity(512);
                        let mut tmp = [0u8; 256];
                        let mut last_rx = Instant::now();
                        while !shared_stop.load(Ordering::Relaxed) {
                            match port.read(&mut tmp) {
                                Ok(n) if n > 0 => {
                                    last_rx = Instant::now();
                                    pending.extend_from_slice(&tmp[..n]);
                                    if pending.len() >= 512 || tmp[..n].iter().any(|&b| b == b'\r' || b == b'\n') {
                                        for epc in extract_scanner_tags(&pending) {
                                            emit_tag(&app_clone, &recent_clone, epc, 0, "scanner");
                                        }
                                        pending.clear();
                                    }
                                }
                                Ok(_) => {}
                                Err(ref e) if e.kind() == std::io::ErrorKind::TimedOut => {
                                    if !pending.is_empty() && last_rx.elapsed() >= Duration::from_millis(45) {
                                        for epc in extract_scanner_tags(&pending) {
                                            emit_tag(&app_clone, &recent_clone, epc, 0, "scanner");
                                        }
                                        pending.clear();
                                    }
                                }
                                Err(_) => break,
                            }
                        }
                        if let Ok(mut st) = status_clone.lock() {
                            if st.scanner_port == cand {
                                st.scanner_connected = false;
                                st.scanner_port.clear();
                            }
                        }
                        push_status(&app_clone, &status_clone);
                    });
                    break;
                }
            }
        }

        if let Ok(mut st) = self.status.lock() {
            if !st.reader_connected && !st.scanner_connected {
                st.message = if available.is_empty() {
                    "Chưa phát hiện cổng USB Serial (/dev/cu.*) nào.".to_string()
                } else {
                    "Không kết nối được bàn đọc RFID trên cổng đã chọn.".to_string()
                };
            }
        }
        push_status(&app, &self.status);
        self.get_status()
    }
}
