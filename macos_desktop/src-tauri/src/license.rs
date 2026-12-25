use base64::engine::general_purpose::STANDARD as B64;
use base64::Engine as _;
use ring::aead::{Aad, LessSafeKey, Nonce, UnboundKey, AES_256_GCM};
use ring::digest::{digest, SHA256};
use ring::rand::{SecureRandom, SystemRandom};
use ring::signature::{RsaPublicKeyComponents, RSA_PKCS1_2048_8192_SHA256};
use serde::{Deserialize, Serialize};
use serde_json::{json, Value};
use std::fs;
use std::path::PathBuf;
use std::process::Command;
use std::sync::Mutex;
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use tauri::Manager;

pub const PRODUCT_CODE: &str = "WMS_DESKTOP";
pub const APP_VERSION: &str = "2.0.0";
const PINNED_SERVER_URL: &str = "https://nhatminh.tech";
const PINNED_HOST: &str = "nhatminh.tech";
const LICENSE_FILE_NAME: &str = "app_license.dat";
const LEGACY_LICENSE_FILE_NAME: &str = "app_license.json";
const ANCHOR_FILE_NAME: &str = ".wms_license_state";
const KEY_MASK: [u8; 8] = [0x5A, 0xC3, 0x91, 0x2E, 0x77, 0x4B, 0xE8, 0x19];
const MASKED_MODULUS: [u8; 256] = [
    0x56, 0xED, 0x1D, 0xCC, 0x74, 0xC6, 0x3D, 0x13, 0xF9, 0x51, 0xC9, 0x1F, 0x4B, 0x8E, 0xD1, 0xD3,
    0x1A, 0x02, 0xBE, 0x07, 0x81, 0x49, 0x41, 0x94, 0xB3, 0xED, 0x4C, 0x59, 0xE8, 0x6B, 0x58, 0x52,
    0xC0, 0x39, 0x7B, 0x9E, 0x14, 0xB8, 0x17, 0x25, 0x80, 0xC9, 0x05, 0x92, 0x86, 0xF5, 0xC2, 0x75,
    0xD0, 0xCE, 0x2A, 0xDA, 0xE8, 0xC8, 0x17, 0xFA, 0xDC, 0xC8, 0x55, 0x35, 0xE2, 0xB6, 0x02, 0xBB,
    0x9D, 0xE2, 0x75, 0x7E, 0xAC, 0x58, 0xA0, 0xA4, 0x9D, 0xA4, 0x10, 0x8B, 0xF2, 0x99, 0x7D, 0x26,
    0x99, 0x98, 0x31, 0xE2, 0x67, 0x70, 0x15, 0x12, 0x58, 0x8B, 0x22, 0x10, 0xC5, 0x51, 0xF8, 0xB5,
    0x1B, 0xC7, 0x65, 0x60, 0xDB, 0x68, 0xCE, 0x92, 0xBD, 0x0E, 0x88, 0x7C, 0x24, 0x00, 0x73, 0x1C,
    0xCC, 0xC7, 0x63, 0xCD, 0xF0, 0xB7, 0x2D, 0xA5, 0xB6, 0x76, 0x5B, 0x42, 0xBA, 0xEE, 0xBF, 0x5C,
    0xCF, 0xEB, 0xE0, 0x36, 0x46, 0x47, 0x6C, 0x99, 0x70, 0x7C, 0xD4, 0xB8, 0x13, 0x53, 0x77, 0x99,
    0x12, 0xF9, 0x86, 0xFD, 0x66, 0xBD, 0xCC, 0x7F, 0x39, 0xA6, 0x57, 0x7A, 0x08, 0xBA, 0xDF, 0x2E,
    0x4A, 0x10, 0xC1, 0x54, 0xC8, 0x15, 0x71, 0x30, 0x68, 0xB1, 0xE8, 0xC7, 0x13, 0x0A, 0x7A, 0x3D,
    0x7A, 0x8E, 0xD8, 0x38, 0x36, 0xD3, 0xBB, 0x06, 0xD1, 0xDA, 0xB4, 0x06, 0xC6, 0x57, 0x23, 0x8F,
    0xEE, 0x48, 0xCF, 0xDF, 0xEE, 0x72, 0x0E, 0xF5, 0x44, 0x6F, 0x42, 0x0E, 0x17, 0x06, 0x20, 0xD5,
    0x8D, 0xFA, 0x2C, 0x0B, 0x7C, 0x52, 0xC6, 0xBC, 0xF5, 0x67, 0xD0, 0x8A, 0x03, 0x19, 0x77, 0x88,
    0x41, 0xE4, 0xEE, 0x9F, 0x49, 0xE1, 0x73, 0x19, 0xD8, 0x1F, 0x95, 0xF1, 0x36, 0xA4, 0x34, 0x4A,
    0xF1, 0x35, 0xFC, 0xDB, 0xFC, 0x5D, 0x99, 0x66, 0x58, 0xC5, 0x3F, 0xC8, 0x60, 0x5A, 0x23, 0xDB,
];

#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct AppLicenseCertificate {
    pub license_key: String,
    pub customer_name: String,
    pub product_code: String,
    pub machine_id: String,
    pub expires_at: String,
    pub issued_at_utc: String,
    pub offline_until_utc: String,
    pub offline_grace_days: i64,
    pub signature: String,
    pub server_url: String,
    pub last_verified_utc: String,
    pub last_seen_utc: String,
}

#[derive(Serialize)]
pub struct MachineInfo {
    pub hardware_uuid: String,
    pub machine_name: String,
    pub os_info: String,
    pub cpu_count: usize,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LicenseActionResult {
    pub ok: bool,
    pub message: String,
    pub certificate: Option<AppLicenseCertificate>,
    pub offline_grace_mode: bool,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LicenseWaitResult {
    pub ok: bool,
    pub pending: bool,
    pub message: String,
    pub certificate: Option<AppLicenseCertificate>,
    pub offline_grace_mode: bool,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LicenseVerifyResult {
    pub ok: bool,
    pub revoked: bool,
    pub message: String,
    pub certificate: Option<AppLicenseCertificate>,
    pub offline_grace_mode: bool,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LicenseStartupResult {
    pub ok: bool,
    pub reason: String,
    pub certificate: Option<AppLicenseCertificate>,
    pub offline_grace_mode: bool,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LicenseStateSnapshot {
    pub machine_id: String,
    pub certificate: Option<AppLicenseCertificate>,
    pub offline_grace_mode: bool,
}

pub struct LicenseState {
    inner: Mutex<(Option<AppLicenseCertificate>, bool)>,
}

impl Default for LicenseState {
    fn default() -> Self {
        Self {
            inner: Mutex::new((None, false)),
        }
    }
}

pub fn collect_machine_info() -> MachineInfo {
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

pub fn compute_machine_id(info: &MachineInfo) -> String {
    let raw = format!(
        "{}|{}|{}",
        info.hardware_uuid.trim().to_uppercase(),
        info.machine_name.trim().to_uppercase(),
        info.cpu_count
    );
    let hash = digest(&SHA256, raw.as_bytes());
    let b = hash.as_ref();
    format!(
        "PC-{:02X}{:02X}-{:02X}{:02X}-{:02X}{:02X}-{:02X}{:02X}",
        b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7]
    )
}

fn decode_public_modulus() -> [u8; 256] {
    let mut out = [0u8; 256];
    for (i, byte) in MASKED_MODULUS.iter().enumerate() {
        out[i] = byte ^ KEY_MASK[(i * 3 + 1) % KEY_MASK.len()] ^ ((i.wrapping_mul(17).wrapping_add(0x3D)) as u8);
    }
    out
}

fn build_canonical_payload(cert: &AppLicenseCertificate) -> String {
    [
        "WMS_APP_LIC_V2".to_string(),
        B64.encode(cert.license_key.as_bytes()),
        B64.encode(cert.customer_name.as_bytes()),
        B64.encode(cert.product_code.as_bytes()),
        B64.encode(cert.machine_id.as_bytes()),
        B64.encode(cert.expires_at.as_bytes()),
        B64.encode(cert.issued_at_utc.as_bytes()),
        B64.encode(cert.offline_until_utc.as_bytes()),
        cert.offline_grace_days.to_string(),
    ]
    .join("|")
}

fn verify_certificate_signature(cert: &AppLicenseCertificate) -> bool {
    let sig_b64 = cert.signature.trim();
    if sig_b64.is_empty() {
        return false;
    }
    let sig_bytes = match B64.decode(sig_b64) {
        Ok(b) => b,
        Err(_) => return false,
    };
    let modulus = decode_public_modulus();
    let payload = build_canonical_payload(cert);
    let pk = RsaPublicKeyComponents {
        n: &modulus[..],
        e: &[0x01, 0x00, 0x01],
    };
    pk.verify(&RSA_PKCS1_2048_8192_SHA256, payload.as_bytes(), &sig_bytes)
        .is_ok()
}

fn storage_dir(app: &tauri::AppHandle) -> Result<PathBuf, String> {
    let dir = app.path().app_data_dir().map_err(|e| e.to_string())?;
    fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    Ok(dir)
}

fn derive_storage_key(machine_id: &str) -> [u8; 32] {
    let seed = format!("{machine_id}|WmsNative.MacLicense.v3|{PRODUCT_CODE}");
    let d = digest(&SHA256, seed.as_bytes());
    let mut key = [0u8; 32];
    key.copy_from_slice(d.as_ref());
    key
}

fn encrypt_bytes(machine_id: &str, plain: &[u8]) -> Option<Vec<u8>> {
    let key_bytes = derive_storage_key(machine_id);
    let unbound = UnboundKey::new(&AES_256_GCM, &key_bytes).ok()?;
    let key = LessSafeKey::new(unbound);
    let rng = SystemRandom::new();
    let mut nonce_bytes = [0u8; 12];
    rng.fill(&mut nonce_bytes).ok()?;
    let nonce = Nonce::assume_unique_for_key(nonce_bytes);
    let mut in_out = plain.to_vec();
    key.seal_in_place_append_tag(nonce, Aad::empty(), &mut in_out)
        .ok()?;
    let mut out = Vec::with_capacity(12 + in_out.len());
    out.extend_from_slice(&nonce_bytes);
    out.extend_from_slice(&in_out);
    Some(out)
}

fn decrypt_bytes(machine_id: &str, blob: &[u8]) -> Option<Vec<u8>> {
    if blob.len() < 12 + 16 {
        return None;
    }
    let key_bytes = derive_storage_key(machine_id);
    let unbound = UnboundKey::new(&AES_256_GCM, &key_bytes).ok()?;
    let key = LessSafeKey::new(unbound);
    let mut nonce_bytes = [0u8; 12];
    nonce_bytes.copy_from_slice(&blob[..12]);
    let nonce = Nonce::assume_unique_for_key(nonce_bytes);
    let mut buf = blob[12..].to_vec();
    let plain = key.open_in_place(nonce, Aad::empty(), &mut buf).ok()?;
    Some(plain.to_vec())
}

fn now_epoch_secs() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .map(|d| d.as_secs() as i64)
        .unwrap_or(0)
}

fn days_from_civil(y: i64, m: u32, d: u32) -> i64 {
    let y = y - if m <= 2 { 1 } else { 0 };
    let era = if y >= 0 { y } else { y - 399 } / 400;
    let yoe = (y - era * 400) as u64;
    let mp = m as u64;
    let doy = (153 * (if mp > 2 { mp - 3 } else { mp + 9 }) + 2) / 5 + d as u64 - 1;
    let doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    era * 146097 + doe as i64 - 719468
}

fn civil_from_days(z: i64) -> (i64, u32, u32) {
    let z = z + 719468;
    let era = if z >= 0 { z } else { z - 146096 } / 146097;
    let doe = (z - era * 146097) as u64;
    let yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
    let y = yoe as i64 + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = (doy - (153 * mp + 2) / 5 + 1) as u32;
    let m = (if mp < 10 { mp + 3 } else { mp - 9 }) as u32;
    let year = y + if m <= 2 { 1 } else { 0 };
    (year, m, d)
}

fn format_utc_iso(epoch: i64) -> String {
    let days = epoch.div_euclid(86_400);
    let secs = epoch.rem_euclid(86_400);
    let (y, m, d) = civil_from_days(days);
    let hh = secs / 3600;
    let mm = (secs % 3600) / 60;
    let ss = secs % 60;
    format!("{y:04}-{m:02}-{d:02}T{hh:02}:{mm:02}:{ss:02}Z")
}

fn parse_date_end_epoch(s: &str) -> Option<i64> {
    let t = s.trim();
    if t.len() < 10 {
        return None;
    }
    let y: i64 = t[0..4].parse().ok()?;
    let m: u32 = t[5..7].parse().ok()?;
    let d: u32 = t[8..10].parse().ok()?;
    if !(1..=12).contains(&m) || !(1..=31).contains(&d) {
        return None;
    }
    Some(days_from_civil(y, m, d) * 86_400 + 86_399)
}

fn parse_utc_iso_epoch(s: &str) -> Option<i64> {
    let t = s.trim();
    if t.len() < 20 {
        return None;
    }
    let y: i64 = t[0..4].parse().ok()?;
    let m: u32 = t[5..7].parse().ok()?;
    let d: u32 = t[8..10].parse().ok()?;
    let hh: i64 = t[11..13].parse().ok()?;
    let mm: i64 = t[14..16].parse().ok()?;
    let ss: i64 = t[17..19].parse().ok()?;
    if !(1..=12).contains(&m) || !(1..=31).contains(&d) || hh > 23 || mm > 59 || ss > 59 {
        return None;
    }
    Some(days_from_civil(y, m, d) * 86_400 + hh * 3600 + mm * 60 + ss)
}

fn read_anchor_epoch(app: &tauri::AppHandle, machine_id: &str) -> i64 {
    let path = match storage_dir(app) {
        Ok(d) => d.join(ANCHOR_FILE_NAME),
        Err(_) => return 0,
    };
    let blob = match fs::read(path) {
        Ok(b) => b,
        Err(_) => return 0,
    };
    let plain = match decrypt_bytes(machine_id, &blob) {
        Some(p) => p,
        None => return 0,
    };
    String::from_utf8(plain)
        .ok()
        .and_then(|s| s.trim().parse::<i64>().ok())
        .unwrap_or(0)
}

fn write_anchor_epoch(app: &tauri::AppHandle, machine_id: &str, epoch: i64) {
    let existing = read_anchor_epoch(app, machine_id);
    let value = existing.max(epoch);
    if let (Ok(dir), Some(enc)) = (storage_dir(app), encrypt_bytes(machine_id, value.to_string().as_bytes())) {
        let _ = fs::write(dir.join(ANCHOR_FILE_NAME), enc);
    }
}

fn load_local_cert(app: &tauri::AppHandle, machine_id: &str) -> Option<AppLicenseCertificate> {
    let dir = storage_dir(app).ok()?;
    let enc_path = dir.join(LICENSE_FILE_NAME);
    if enc_path.exists() {
        let blob = fs::read(&enc_path).ok()?;
        let plain = decrypt_bytes(machine_id, &blob)?;
        let cert: AppLicenseCertificate = serde_json::from_slice(&plain).ok()?;
        if !cert.license_key.is_empty() {
            return Some(cert);
        }
    }
    let legacy_path = dir.join(LEGACY_LICENSE_FILE_NAME);
    if legacy_path.exists() {
        let text = fs::read_to_string(&legacy_path).ok()?;
        let cert: AppLicenseCertificate = serde_json::from_str(&text).ok()?;
        if !cert.license_key.is_empty() {
            save_local_cert(app, machine_id, Some(&cert));
            let _ = fs::remove_file(&legacy_path);
            return Some(cert);
        }
    }
    None
}

fn save_local_cert(app: &tauri::AppHandle, machine_id: &str, cert: Option<&AppLicenseCertificate>) {
    let dir = match storage_dir(app) {
        Ok(d) => d,
        Err(_) => return,
    };
    let enc_path = dir.join(LICENSE_FILE_NAME);
    let legacy_path = dir.join(LEGACY_LICENSE_FILE_NAME);
    let _ = fs::remove_file(&legacy_path);
    match cert {
        None => {
            let _ = fs::remove_file(&enc_path);
        }
        Some(c) => {
            let mut copy = c.clone();
            copy.server_url = PINNED_SERVER_URL.to_string();
            if let Ok(json_bytes) = serde_json::to_vec(&copy) {
                if let Some(enc) = encrypt_bytes(machine_id, &json_bytes) {
                    let _ = fs::write(&enc_path, enc);
                }
            }
            if let Some(ep) = parse_utc_iso_epoch(&copy.last_seen_utc) {
                write_anchor_epoch(app, machine_id, ep);
            }
        }
    }
}

fn is_pinned_url(url: &str) -> bool {
    if let Ok(parsed) = reqwest::Url::parse(url.trim()) {
        if parsed.scheme().eq_ignore_ascii_case("https") {
            if let Some(host) = parsed.host_str() {
                let h = host.to_lowercase();
                return h == PINNED_HOST || h.ends_with(&format!(".{PINNED_HOST}"));
            }
        }
    }
    false
}

fn normalize_pinned_url(url: Option<&str>) -> String {
    let raw = url.unwrap_or(PINNED_SERVER_URL).trim().trim_end_matches('/');
    if raw.is_empty() {
        return PINNED_SERVER_URL.to_string();
    }
    let with_scheme = if raw.starts_with("http://") || raw.starts_with("https://") {
        raw.to_string()
    } else {
        format!("https://{raw}")
    };
    if is_pinned_url(&with_scheme) {
        with_scheme
    } else {
        PINNED_SERVER_URL.to_string()
    }
}

async fn post_license_json(endpoint: &str, payload: &Value, timeout_secs: u64) -> Result<Value, String> {
    let url = format!("{}{endpoint}", normalize_pinned_url(None));
    if !is_pinned_url(&url) {
        return Err("Địa chỉ máy chủ bản quyền không hợp lệ.".to_string());
    }
    let client = reqwest::Client::builder()
        .redirect(reqwest::redirect::Policy::none())
        .timeout(Duration::from_secs(timeout_secs))
        .build()
        .map_err(|e| e.to_string())?;
    let resp = client
        .post(&url)
        .header("Content-Type", "application/json")
        .header("Accept", "application/json")
        .json(payload)
        .send()
        .await
        .map_err(|e| format!("Không thể kết nối máy chủ bản quyền: {e}"))?;
    let text = resp
        .text()
        .await
        .map_err(|e| format!("Lỗi đọc phản hồi máy chủ bản quyền: {e}"))?;
    serde_json::from_str(&text).map_err(|e| format!("Phản hồi máy chủ bản quyền không hợp lệ: {e}"))
}

fn json_str(v: &Value, key: &str) -> String {
    v.get(key)
        .and_then(|x| x.as_str())
        .unwrap_or("")
        .to_string()
}

fn parse_certificate(resp: &Value) -> Option<AppLicenseCertificate> {
    let c = resp.get("certificate")?;
    if !c.is_object() {
        return None;
    }
    let now_iso = format_utc_iso(now_epoch_secs());
    let grace = c
        .get("offlineGraceDays")
        .and_then(|x| x.as_i64())
        .unwrap_or(7);
    Some(AppLicenseCertificate {
        license_key: json_str(c, "licenseKey").trim().to_uppercase(),
        customer_name: json_str(c, "customerName"),
        product_code: json_str(c, "productCode"),
        machine_id: json_str(c, "machineId").trim().to_uppercase(),
        expires_at: json_str(c, "expiresAt"),
        issued_at_utc: json_str(c, "issuedAtUtc"),
        offline_until_utc: json_str(c, "offlineUntilUtc"),
        offline_grace_days: if grace > 0 { grace } else { 7 },
        signature: json_str(c, "signature"),
        server_url: PINNED_SERVER_URL.to_string(),
        last_verified_utc: now_iso.clone(),
        last_seen_utc: now_iso,
    })
}

fn is_supported_product_code(code: &str) -> bool {
    matches!(
        code.trim().to_ascii_uppercase().as_str(),
        "WMS" | "WMS_ONLY" | "WMS_POS" | "WMS_NOPRINT" | "WMS_PRINT" | "WMS_DESKTOP" | "WMS_FULL"
    )
}

fn is_valid_cert_for_machine(cert: &AppLicenseCertificate, machine_id: &str) -> bool {
    is_supported_product_code(&cert.product_code)
        && cert.machine_id.eq_ignore_ascii_case(machine_id)
        && verify_certificate_signature(cert)
}

fn validate_offline_cert(
    app: &tauri::AppHandle,
    machine_id: &str,
    cert: &AppLicenseCertificate,
) -> Result<AppLicenseCertificate, String> {
    if !is_valid_cert_for_machine(cert, machine_id) {
        save_local_cert(app, machine_id, None);
        return Err("Dữ liệu bản quyền trên máy không hợp lệ hoặc không khớp thiết bị.".to_string());
    }
    let now = now_epoch_secs();
    if let Some(last_seen) = parse_utc_iso_epoch(&cert.last_seen_utc) {
        if now < last_seen - 2 * 3600 {
            return Err("Đồng hồ hệ thống bị chỉnh lùi. Vui lòng đồng bộ giờ và kết nối Internet để xác thực bản quyền.".to_string());
        }
    }
    let anchor = read_anchor_epoch(app, machine_id);
    if anchor > 0 && now < anchor - 2 * 3600 {
        return Err("Phát hiện thay đổi mốc thời gian bản quyền. Vui lòng đồng bộ giờ và kết nối Internet để xác thực.".to_string());
    }
    match parse_date_end_epoch(&cert.expires_at) {
        Some(exp) if now <= exp => {}
        _ => return Err(format!("Bản quyền ứng dụng đã hết hạn ({}).", cert.expires_at)),
    }
    match parse_utc_iso_epoch(&cert.offline_until_utc) {
        Some(until) if now <= until => {}
        _ => {
            return Err(format!(
                "Đã hết thời gian chạy offline ({} ngày). Vui lòng kết nối Internet để xác thực lại bản quyền.",
                cert.offline_grace_days
            ))
        }
    }
    let mut updated = cert.clone();
    updated.last_seen_utc = format_utc_iso(now);
    save_local_cert(app, machine_id, Some(&updated));
    Ok(updated)
}

#[tauri::command]
pub fn license_get_state(
    app: tauri::AppHandle,
    state: tauri::State<'_, LicenseState>,
) -> LicenseStateSnapshot {
    let info = collect_machine_info();
    let machine_id = compute_machine_id(&info);
    let mut guard = state.inner.lock().unwrap();
    if guard.0.is_none() {
        guard.0 = load_local_cert(&app, &machine_id);
    }
    LicenseStateSnapshot {
        machine_id,
        certificate: guard.0.clone(),
        offline_grace_mode: guard.1,
    }
}

#[tauri::command]
pub async fn license_activate(
    app: tauri::AppHandle,
    state: tauri::State<'_, LicenseState>,
    license_key: String,
) -> Result<LicenseActionResult, String> {
    let norm_key = license_key.trim().to_uppercase();
    if norm_key.is_empty() {
        return Ok(LicenseActionResult {
            ok: false,
            message: "Vui lòng nhập License Key.".to_string(),
            certificate: None,
            offline_grace_mode: false,
        });
    }
    let info = collect_machine_info();
    let machine_id = compute_machine_id(&info);
    let payload = json!({
        "licenseKey": norm_key,
        "machineId": machine_id,
        "machineName": info.machine_name,
        "osInfo": info.os_info,
        "appVersion": APP_VERSION,
        "productCode": PRODUCT_CODE,
    });
    let resp = match post_license_json("/api/v1/license/activate", &payload, 10).await {
        Ok(v) => v,
        Err(e) => {
            return Ok(LicenseActionResult {
                ok: false,
                message: e,
                certificate: None,
                offline_grace_mode: false,
            })
        }
    };
    if !resp.get("valid").and_then(|v| v.as_bool()).unwrap_or(false) {
        let msg = resp
            .get("message")
            .or_else(|| resp.get("detail"))
            .and_then(|v| v.as_str())
            .unwrap_or("Kích hoạt bản quyền thất bại.");
        return Ok(LicenseActionResult {
            ok: false,
            message: msg.to_string(),
            certificate: None,
            offline_grace_mode: false,
        });
    }
    let cert = match parse_certificate(&resp) {
        Some(c) if is_valid_cert_for_machine(&c, &machine_id) => c,
        _ => {
            return Ok(LicenseActionResult {
                ok: false,
                message: "Chứng chỉ bản quyền từ máy chủ không hợp lệ hoặc sai chữ ký số.".to_string(),
                certificate: None,
                offline_grace_mode: false,
            })
        }
    };
    save_local_cert(&app, &machine_id, Some(&cert));
    *state.inner.lock().unwrap() = (Some(cert.clone()), false);
    Ok(LicenseActionResult {
        ok: true,
        message: "Kích hoạt bản quyền thành công.".to_string(),
        certificate: Some(cert),
        offline_grace_mode: false,
    })
}

#[tauri::command]
pub async fn license_activate_by_machine(
    app: tauri::AppHandle,
    state: tauri::State<'_, LicenseState>,
) -> Result<LicenseActionResult, String> {
    let info = collect_machine_info();
    let machine_id = compute_machine_id(&info);
    let payload = json!({
        "machineId": machine_id,
        "machineName": info.machine_name,
        "osInfo": info.os_info,
        "appVersion": APP_VERSION,
        "productCode": PRODUCT_CODE,
    });
    let resp = match post_license_json("/api/v1/license/activate-by-machine", &payload, 10).await {
        Ok(v) => v,
        Err(e) => {
            return Ok(LicenseActionResult {
                ok: false,
                message: e,
                certificate: None,
                offline_grace_mode: false,
            })
        }
    };
    if !resp.get("valid").and_then(|v| v.as_bool()).unwrap_or(false) {
        let msg = resp
            .get("message")
            .or_else(|| resp.get("detail"))
            .and_then(|v| v.as_str())
            .unwrap_or("Mã thiết bị chưa được cấp bản quyền.");
        return Ok(LicenseActionResult {
            ok: false,
            message: msg.to_string(),
            certificate: None,
            offline_grace_mode: false,
        });
    }
    let cert = match parse_certificate(&resp) {
        Some(c) if is_valid_cert_for_machine(&c, &machine_id) => c,
        _ => {
            return Ok(LicenseActionResult {
                ok: false,
                message: "Chứng chỉ bản quyền từ máy chủ không hợp lệ hoặc sai chữ ký số.".to_string(),
                certificate: None,
                offline_grace_mode: false,
            })
        }
    };
    save_local_cert(&app, &machine_id, Some(&cert));
    *state.inner.lock().unwrap() = (Some(cert.clone()), false);
    Ok(LicenseActionResult {
        ok: true,
        message: "Kích hoạt bản quyền thành công.".to_string(),
        certificate: Some(cert),
        offline_grace_mode: false,
    })
}

#[tauri::command]
pub async fn license_wait_activation(
    app: tauri::AppHandle,
    state: tauri::State<'_, LicenseState>,
    timeout_ms: Option<u64>,
) -> Result<LicenseWaitResult, String> {
    let t_ms = timeout_ms.unwrap_or(10_000).min(30_000);
    let info = collect_machine_info();
    let machine_id = compute_machine_id(&info);
    let payload = json!({
        "machineId": machine_id,
        "machineName": info.machine_name,
        "osInfo": info.os_info,
        "appVersion": APP_VERSION,
        "productCode": PRODUCT_CODE,
        "timeoutMs": t_ms,
    });
    let resp = match post_license_json("/api/v1/license/wait-activation", &payload, (t_ms / 1000) + 6).await {
        Ok(v) => v,
        Err(e) => {
            return Ok(LicenseWaitResult {
                ok: false,
                pending: false,
                message: e,
                certificate: None,
                offline_grace_mode: false,
            })
        }
    };
    if !resp.get("valid").and_then(|v| v.as_bool()).unwrap_or(false) {
        let pending = resp.get("pending").and_then(|v| v.as_bool()).unwrap_or(false);
        let msg = resp
            .get("message")
            .or_else(|| resp.get("detail"))
            .and_then(|v| v.as_str())
            .unwrap_or("Đang chờ cấp quyền...");
        return Ok(LicenseWaitResult {
            ok: false,
            pending,
            message: msg.to_string(),
            certificate: None,
            offline_grace_mode: false,
        });
    }
    let cert = match parse_certificate(&resp) {
        Some(c) if is_valid_cert_for_machine(&c, &machine_id) => c,
        _ => {
            return Ok(LicenseWaitResult {
                ok: false,
                pending: false,
                message: "Chứng chỉ bản quyền từ máy chủ không hợp lệ.".to_string(),
                certificate: None,
                offline_grace_mode: false,
            })
        }
    };
    save_local_cert(&app, &machine_id, Some(&cert));
    *state.inner.lock().unwrap() = (Some(cert.clone()), false);
    Ok(LicenseWaitResult {
        ok: true,
        pending: false,
        message: "Kích hoạt bản quyền thành công.".to_string(),
        certificate: Some(cert),
        offline_grace_mode: false,
    })
}

async fn reverify_inner(
    app: &tauri::AppHandle,
    state: &tauri::State<'_, LicenseState>,
    machine_id: &str,
) -> LicenseVerifyResult {
    let cert_opt = {
        let mut guard = state.inner.lock().unwrap();
        if guard.0.is_none() {
            guard.0 = load_local_cert(app, machine_id);
        }
        guard.0.clone()
    };
    let cert = match cert_opt {
        Some(c) => c,
        None => {
            return LicenseVerifyResult {
                ok: false,
                revoked: false,
                message: "Ứng dụng chưa được kích hoạt bản quyền.".to_string(),
                certificate: None,
                offline_grace_mode: false,
            }
        }
    };
    let payload = json!({
        "licenseKey": cert.license_key,
        "machineId": machine_id,
        "appVersion": APP_VERSION,
        "productCode": PRODUCT_CODE,
    });
    let resp = match post_license_json("/api/v1/license/verify", &payload, 8).await {
        Ok(v) => v,
        Err(e) => {
            return LicenseVerifyResult {
                ok: false,
                revoked: false,
                message: e,
                certificate: Some(cert),
                offline_grace_mode: true,
            }
        }
    };
    if !resp.get("valid").and_then(|v| v.as_bool()).unwrap_or(false) {
        let msg = resp
            .get("message")
            .or_else(|| resp.get("detail"))
            .and_then(|v| v.as_str())
            .unwrap_or("Bản quyền đã bị thu hồi hoặc hết hạn.");
        save_local_cert(app, machine_id, None);
        *state.inner.lock().unwrap() = (None, false);
        return LicenseVerifyResult {
            ok: false,
            revoked: true,
            message: msg.to_string(),
            certificate: None,
            offline_grace_mode: false,
        };
    }
    let refreshed = match parse_certificate(&resp) {
        Some(c) if is_valid_cert_for_machine(&c, machine_id) => c,
        _ => {
            return LicenseVerifyResult {
                ok: false,
                revoked: false,
                message: "Chữ ký xác thực từ máy chủ không hợp lệ.".to_string(),
                certificate: Some(cert),
                offline_grace_mode: true,
            }
        }
    };
    save_local_cert(app, machine_id, Some(&refreshed));
    *state.inner.lock().unwrap() = (Some(refreshed.clone()), false);
    LicenseVerifyResult {
        ok: true,
        revoked: false,
        message: "Đã xác thực bản quyền trực tuyến thành công.".to_string(),
        certificate: Some(refreshed),
        offline_grace_mode: false,
    }
}

#[tauri::command]
pub async fn license_reverify(
    app: tauri::AppHandle,
    state: tauri::State<'_, LicenseState>,
) -> Result<LicenseVerifyResult, String> {
    let info = collect_machine_info();
    let machine_id = compute_machine_id(&info);
    Ok(reverify_inner(&app, &state, &machine_id).await)
}

#[tauri::command]
pub async fn license_validate_startup(
    app: tauri::AppHandle,
    state: tauri::State<'_, LicenseState>,
) -> Result<LicenseStartupResult, String> {
    let info = collect_machine_info();
    let machine_id = compute_machine_id(&info);
    let cert_opt = load_local_cert(&app, &machine_id);
    if cert_opt.is_none() {
        let auto = license_activate_by_machine(app, state).await?;
        if auto.ok {
            return Ok(LicenseStartupResult {
                ok: true,
                reason: String::new(),
                certificate: auto.certificate,
                offline_grace_mode: false,
            });
        }
        return Ok(LicenseStartupResult {
            ok: false,
            reason: "Ứng dụng chưa được kích hoạt bản quyền.".to_string(),
            certificate: None,
            offline_grace_mode: false,
        });
    }
    let cert = cert_opt.unwrap();
    if !is_valid_cert_for_machine(&cert, &machine_id) {
        save_local_cert(&app, &machine_id, None);
        *state.inner.lock().unwrap() = (None, false);
        return Ok(LicenseStartupResult {
            ok: false,
            reason: "Dữ liệu bản quyền trên máy không hợp lệ hoặc không khớp thiết bị.".to_string(),
            certificate: None,
            offline_grace_mode: false,
        });
    }
    *state.inner.lock().unwrap() = (Some(cert.clone()), false);
    let verified = reverify_inner(&app, &state, &machine_id).await;
    if verified.ok {
        return Ok(LicenseStartupResult {
            ok: true,
            reason: String::new(),
            certificate: verified.certificate,
            offline_grace_mode: false,
        });
    }
    if verified.revoked {
        return Ok(LicenseStartupResult {
            ok: false,
            reason: verified.message,
            certificate: None,
            offline_grace_mode: false,
        });
    }
    match validate_offline_cert(&app, &machine_id, &cert) {
        Ok(updated) => {
            *state.inner.lock().unwrap() = (Some(updated.clone()), true);
            Ok(LicenseStartupResult {
                ok: true,
                reason: String::new(),
                certificate: Some(updated),
                offline_grace_mode: true,
            })
        }
        Err(reason) => Ok(LicenseStartupResult {
            ok: false,
            reason,
            certificate: None,
            offline_grace_mode: false,
        }),
    }
}

#[tauri::command]
pub async fn license_deactivate(
    app: tauri::AppHandle,
    state: tauri::State<'_, LicenseState>,
) -> Result<LicenseActionResult, String> {
    let info = collect_machine_info();
    let machine_id = compute_machine_id(&info);
    let cert_opt = {
        let guard = state.inner.lock().unwrap();
        guard.0.clone()
    }
    .or_else(|| load_local_cert(&app, &machine_id));
    if cert_opt.is_none() {
        save_local_cert(&app, &machine_id, None);
        *state.inner.lock().unwrap() = (None, false);
        return Ok(LicenseActionResult {
            ok: true,
            message: "Đã xóa bản quyền cục bộ.".to_string(),
            certificate: None,
            offline_grace_mode: false,
        });
    }
    let cert = cert_opt.unwrap();
    let payload = json!({
        "licenseKey": cert.license_key,
        "machineId": machine_id,
    });
    let sent = post_license_json("/api/v1/license/deactivate", &payload, 6)
        .await
        .is_ok();
    save_local_cert(&app, &machine_id, None);
    *state.inner.lock().unwrap() = (None, false);
    let msg = if sent {
        "Đã hủy kích hoạt bản quyền trên máy này và giải phóng slot."
    } else {
        "Đã xóa bản quyền trên máy này (không kết nối được server để giải phóng slot tự động)."
    };
    Ok(LicenseActionResult {
        ok: true,
        message: msg.to_string(),
        certificate: None,
        offline_grace_mode: false,
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn decoded_modulus_matches_original_rsa_key() {
        let expected = B64
            .decode("qNRbLb4OsE//8Dd2Cc7UB5QryBZbsdy4pXyiwLobTfZeIB2f/lD6GaZIGxvklafBfse86xJQ6vbquVuMkKZ3PyMb818m0G24W8UuIvCZOLLXcYez/cjI/o7aDMnXYa3RRR7DIXHA425bT9a1BiDWaKIOtbxK7xBpQEcVu4g+ChixUiZXDA9hRfZdqlHRk/LNHFBwbDzF0dOvtzlj2kpKClSJJ9WifRyMzrB2zvHqnwlUB86JTMvGimcrOj80x9aL0DHJfuR6Q2kCjvwnlYblwUOTGtpmapvQo7Z+05GpomyfvcheY8neZb7eS7iUBBG+H3yqKsaFJCoudPGx0goWHw==")
            .unwrap();
        let actual = decode_public_modulus();
        assert_eq!(actual.len(), 256);
        assert_eq!(&actual[..], expected.as_slice());
    }

    #[test]
    fn aes_gcm_roundtrip_and_tamper_detection() {
        let mid = "PC-1111-2222-3333-4444";
        let plain = b"license-payload-check";
        let mut enc = encrypt_bytes(mid, plain).expect("encrypt");
        let dec = decrypt_bytes(mid, &enc).expect("decrypt");
        assert_eq!(dec.as_slice(), plain);
        let wrong_mid = decrypt_bytes("PC-9999-8888-7777-6666", &enc);
        assert!(wrong_mid.is_none());
        let last = enc.len() - 1;
        enc[last] ^= 0x01;
        assert!(decrypt_bytes(mid, &enc).is_none());
    }

    #[test]
    fn url_pinning_blocks_http_and_foreign_hosts() {
        assert!(is_pinned_url("https://nhatminh.tech"));
        assert!(is_pinned_url("https://api.nhatminh.tech/api/v1/license/verify"));
        assert!(!is_pinned_url("http://nhatminh.tech"));
        assert!(!is_pinned_url("https://evil.com"));
        assert!(!is_pinned_url("https://nhatminh.tech.evil.com"));
        assert_eq!(normalize_pinned_url(Some("http://evil.com")), PINNED_SERVER_URL);
        assert_eq!(normalize_pinned_url(Some("http://nhatminh.tech")), PINNED_SERVER_URL);
    }

    #[test]
    fn rejects_forged_rsa_signature() {
        let cert = AppLicenseCertificate {
            license_key: "TEST-KEY".to_string(),
            customer_name: "Test".to_string(),
            product_code: PRODUCT_CODE.to_string(),
            machine_id: "PC-1111-2222-3333-4444".to_string(),
            expires_at: "2099-12-31".to_string(),
            issued_at_utc: "2026-01-01T00:00:00Z".to_string(),
            offline_until_utc: "2099-12-31T00:00:00Z".to_string(),
            offline_grace_days: 7,
            signature: B64.encode([0u8; 256]),
            server_url: PINNED_SERVER_URL.to_string(),
            last_verified_utc: "2026-01-01T00:00:00Z".to_string(),
            last_seen_utc: "2026-01-01T00:00:00Z".to_string(),
        };
        assert!(!verify_certificate_signature(&cert));
    }

    #[test]
    fn iso_utc_epoch_roundtrip() {
        let iso = "2026-12-25T10:04:10Z";
        let ep = parse_utc_iso_epoch(iso).expect("parse iso");
        assert_eq!(format_utc_iso(ep), iso);
        let exp = parse_date_end_epoch("2026-12-25").expect("parse date");
        assert!(exp > ep);
    }

    #[test]
    #[ignore]
    fn live_server_rejects_invalid_key_and_machine() {
        tauri::async_runtime::block_on(async {
            let activate_res = post_license_json(
                "/api/v1/license/activate",
                &json!({
                    "licenseKey": "INVALID-TEST-KEY-0000",
                    "machineId": "PC-0000-0000-0000-0000",
                    "machineName": "TEST",
                    "osInfo": "test",
                    "appVersion": APP_VERSION,
                    "productCode": PRODUCT_CODE,
                }),
                10,
            )
            .await
            .expect("activate request");
            assert_eq!(activate_res.get("valid").and_then(|v| v.as_bool()), Some(false));
            assert_eq!(activate_res.get("code").and_then(|v| v.as_str()), Some("NOT_FOUND"));

            let machine_res = post_license_json(
                "/api/v1/license/activate-by-machine",
                &json!({
                    "machineId": "PC-0000-0000-0000-0000",
                    "machineName": "TEST",
                    "osInfo": "test",
                    "appVersion": APP_VERSION,
                    "productCode": PRODUCT_CODE,
                }),
                10,
            )
            .await
            .expect("activate-by-machine request");
            assert_eq!(machine_res.get("valid").and_then(|v| v.as_bool()), Some(false));
            assert_eq!(
                machine_res.get("code").and_then(|v| v.as_str()),
                Some("MACHINE_NOT_REGISTERED")
            );
        });
    }
}
