use std::sync::atomic::{AtomicBool, AtomicU32, Ordering};

use base64::Engine;
use base64::engine::general_purpose::STANDARD as B64;
use rsa::pkcs1v15::{Signature, VerifyingKey};
use rsa::signature::Verifier;
use rsa::{BigUint, RsaPublicKey};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};

const EXPECTED_KEY_FP_HEX: &str =
    "117D6978BE090AEBD695F149664EA778B846C30373A0C7A50F2FE088539FF9CE";
const OBFUSCATED_MODULUS_CHUNKS: [&str; 4] = [
    "557E38F52F40B7B34A92ECE640C82BB3F9F15B5E5A4F6BD480EEE9C043AD22D2C36A1E674F3EDD85F34AE0AB8DB33895733D0F8333CEBDFA2F0B30AC09F078FB",
    "9E71D0C777DEAA042EE7B572F95F87C6FAEBD4BB3C76BFD26B8807096E1782351814009900EE04324E8D6DC52FC6897C6FB4C694ABB107A5C5353E5BD128C59C",
    "CC78C50F1DC1E639C3BFF14118158DF9F10A63A4BDBBE63F0AA5F2E3A37CA5AE4943A4AD9393BB901B320DFE184C80DDD97DFD61EDD511062219D19F2D1159CF",
    "EDDB6A6635F40455F72CE7F71CC0DA35EE89C95227546C7CC664F593A85F0D0842378B669267B9B92B9C70483D62CE2A52465982A75BB3662B865AD10B9C591B",
];

pub const LICENSE_FLAG_WMS: u32 = 1;
pub const LICENSE_FLAG_POS: u32 = 2;
pub const LICENSE_FLAG_PRINT: u32 = 4;

static NATIVE_LICENSE_ACTIVE: AtomicBool = AtomicBool::new(false);
static NATIVE_LICENSE_FLAGS: AtomicU32 = AtomicU32::new(0);

pub fn product_code_flags(product_code: &str) -> Option<u32> {
    match product_code.trim().to_ascii_uppercase().as_str() {
        "WMS" | "WMS_ONLY" => Some(LICENSE_FLAG_WMS),
        "WMS_POS" | "WMS_NOPRINT" => Some(LICENSE_FLAG_WMS | LICENSE_FLAG_POS),
        "WMS_PRINT" => Some(LICENSE_FLAG_WMS | LICENSE_FLAG_PRINT),
        "WMS_DESKTOP" | "WMS_FULL" => Some(LICENSE_FLAG_WMS | LICENSE_FLAG_POS | LICENSE_FLAG_PRINT),
        _ => None,
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default, Serialize, Deserialize)]
pub enum LicenseErrorCode {
    #[default]
    None,
    Empty,
    MalformedJson,
    MissingSignature,
    InvalidSignatureFormat,
    SignatureMismatch,
    MachineIdMismatch,
    Expired,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
pub struct LicenseInfo {
    #[serde(rename = "licenseId", default)]
    pub license_id: String,
    #[serde(rename = "customer", default)]
    pub customer: String,
    #[serde(rename = "machineId", default)]
    pub machine_id: String,
    #[serde(rename = "createdAt", default)]
    pub created_at: String,
    #[serde(rename = "expireDate", default)]
    pub expire_date: String,
    #[serde(rename = "features", default)]
    pub features: Vec<String>,
}

impl LicenseInfo {
    pub fn is_expired_on(&self, utc_today_days: i64, expire_days: i64) -> bool {
        utc_today_days > expire_days
    }

    pub fn days_remaining_on(&self, utc_today_days: i64, expire_days: i64) -> i64 {
        expire_days - utc_today_days
    }

    pub fn is_expiring_soon_on(&self, utc_today_days: i64, expire_days: i64) -> bool {
        let remaining = self.days_remaining_on(utc_today_days, expire_days);
        (0..=30).contains(&remaining)
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
pub struct LicenseValidationResult {
    pub is_valid: bool,
    pub error_code: LicenseErrorCode,
    pub error_message: Option<String>,
    pub license: Option<LicenseInfo>,
}

impl LicenseValidationResult {
    pub fn valid(license: LicenseInfo) -> Self {
        Self {
            is_valid: true,
            error_code: LicenseErrorCode::None,
            error_message: None,
            license: Some(license),
        }
    }

    pub fn invalid(error_code: LicenseErrorCode, error_message: Option<String>) -> Self {
        Self {
            is_valid: false,
            error_code,
            error_message,
            license: None,
        }
    }
}

#[derive(Debug, Clone, Deserialize)]
pub struct AppLicenseV2Cert {
    #[serde(rename = "licenseKey", default)]
    pub license_key: String,
    #[serde(rename = "customerName", default)]
    pub customer_name: String,
    #[serde(rename = "productCode", default)]
    pub product_code: String,
    #[serde(rename = "machineId", default)]
    pub machine_id: String,
    #[serde(rename = "expiresAt", default)]
    pub expires_at: String,
    #[serde(rename = "issuedAtUtc", default)]
    pub issued_at_utc: String,
    #[serde(rename = "offlineUntilUtc", default)]
    pub offline_until_utc: String,
    #[serde(rename = "offlineGraceDays", default)]
    pub offline_grace_days: i32,
    #[serde(rename = "signature", default)]
    pub signature: String,
}

fn hex_to_bytes(hex: &str) -> Option<Vec<u8>> {
    if hex.is_empty() || !hex.len().is_multiple_of(2) {
        return None;
    }
    let mut out = Vec::with_capacity(hex.len() / 2);
    let bytes = hex.as_bytes();
    for i in (0..bytes.len()).step_by(2) {
        let s = std::str::from_utf8(&bytes[i..i + 2]).ok()?;
        let v = u8::from_str_radix(s, 16).ok()?;
        out.push(v);
    }
    Some(out)
}

fn ct_eq(a: &[u8], b: &[u8]) -> bool {
    if a.len() != b.len() {
        return false;
    }
    let mut diff = 0u8;
    for (x, y) in a.iter().zip(b.iter()) {
        diff |= x ^ y;
    }
    diff == 0
}

pub fn resolve_public_key_modulus() -> Option<Vec<u8>> {
    let combined = OBFUSCATED_MODULUS_CHUNKS.concat();
    let enc = hex_to_bytes(&combined)?;
    if enc.len() != 256 {
        return None;
    }
    let mut modulus = vec![0u8; enc.len()];
    for (i, b) in enc.iter().enumerate() {
        let mask = (((i * 73) + 0xA7) ^ 0x5A) as u8;
        modulus[i] = b ^ mask;
    }
    let expected_fp = hex_to_bytes(EXPECTED_KEY_FP_HEX)?;
    let actual_fp = Sha256::digest(&modulus);
    if !ct_eq(&actual_fp, &expected_fp) {
        return None;
    }
    Some(modulus)
}

fn build_canonical_payload_v2(cert: &AppLicenseV2Cert) -> String {
    let b64 = |s: &str| B64.encode(s.as_bytes());
    [
        "WMS_APP_LIC_V2".to_string(),
        b64(&cert.license_key),
        b64(&cert.customer_name),
        b64(&cert.product_code),
        b64(&cert.machine_id),
        b64(&cert.expires_at),
        b64(&cert.issued_at_utc),
        b64(&cert.offline_until_utc),
        cert.offline_grace_days.to_string(),
    ]
    .join("|")
}

fn days_from_civil(y: i64, m: i64, d: i64) -> i64 {
    let y = y - if m <= 2 { 1 } else { 0 };
    let era = if y >= 0 { y } else { y - 399 } / 400;
    let yoe = y - era * 400;
    let mp = m + if m > 2 { -3 } else { 9 };
    let doy = (153 * mp + 2) / 5 + d - 1;
    let doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    era * 146097 + doe - 719468
}

fn parse_ymd_end_of_day_unix(s: &str) -> Option<i64> {
    let t = s.trim();
    if t.len() < 10 {
        return None;
    }
    let y: i64 = t[0..4].parse().ok()?;
    let m: i64 = t[5..7].parse().ok()?;
    let d: i64 = t[8..10].parse().ok()?;
    if !(1..=12).contains(&m) || !(1..=31).contains(&d) {
        return None;
    }
    Some((days_from_civil(y, m, d) + 1) * 86400 - 1)
}

fn parse_utc_iso_unix(s: &str) -> Option<i64> {
    let t = s.trim();
    if t.len() < 20 || !t.ends_with('Z') {
        return None;
    }
    let y: i64 = t[0..4].parse().ok()?;
    let m: i64 = t[5..7].parse().ok()?;
    let d: i64 = t[8..10].parse().ok()?;
    let hh: i64 = t[11..13].parse().ok()?;
    let mm: i64 = t[14..16].parse().ok()?;
    let ss: i64 = t[17..19].parse().ok()?;
    if !(1..=12).contains(&m)
        || !(1..=31).contains(&d)
        || !(0..=23).contains(&hh)
        || !(0..=59).contains(&mm)
        || !(0..=59).contains(&ss)
    {
        return None;
    }
    Some(days_from_civil(y, m, d) * 86400 + hh * 3600 + mm * 60 + ss)
}

pub fn verify_app_license_v2_signature(cert: &AppLicenseV2Cert) -> Result<(), String> {
    if cert.signature.trim().is_empty() {
        return Err("Thiếu chữ ký bản quyền.".into());
    }
    let mod_bytes = resolve_public_key_modulus()
        .ok_or_else(|| "Khóa công khai bị hỏng hoặc đã bị can thiệp.".to_string())?;
    let n = BigUint::from_bytes_be(&mod_bytes);
    let e = BigUint::from(65537u32);
    let pub_key = RsaPublicKey::new(n, e)
        .map_err(|_| "Không thể khởi tạo khóa RSA.".to_string())?;
    let sig_bytes = B64
        .decode(cert.signature.trim())
        .map_err(|_| "Định dạng chữ ký RSA không hợp lệ.".to_string())?;
    let sig = Signature::try_from(sig_bytes.as_slice())
        .map_err(|_| "Độ dài chữ ký RSA không hợp lệ.".to_string())?;
    let payload = build_canonical_payload_v2(cert);
    let vk = VerifyingKey::<Sha256>::new(pub_key);
    vk.verify(payload.as_bytes(), &sig)
        .map_err(|_| "Chữ ký số bản quyền không hợp lệ.".to_string())
}

pub fn activate_native_license_v2(
    cert_json: &str,
    expected_machine_id: &str,
    expected_product_code: &str,
    now_unix_secs: i64,
) -> Result<(), String> {
    let cert: AppLicenseV2Cert = serde_json::from_str(cert_json)
        .map_err(|_| "Dữ liệu chứng chỉ bản quyền không hợp lệ.".to_string())?;
    verify_app_license_v2_signature(&cert)?;
    let flags = product_code_flags(&cert.product_code)
        .ok_or_else(|| "Mã gói sản phẩm bản quyền không được hỗ trợ.".to_string())?;
    let expected_prod = expected_product_code.trim();
    if !expected_prod.is_empty() {
        let same_exact = cert.product_code.trim().eq_ignore_ascii_case(expected_prod);
        let same_wms_family = product_code_flags(expected_prod).is_some();
        if !same_exact && !same_wms_family {
            return Err("Mã sản phẩm bản quyền không khớp.".into());
        }
    }
    if !expected_machine_id.trim().is_empty()
        && !cert
            .machine_id
            .trim()
            .eq_ignore_ascii_case(expected_machine_id.trim())
    {
        return Err("Mã thiết bị bản quyền không khớp.".into());
    }
    if now_unix_secs > 0 {
        let exp_unix = parse_ymd_end_of_day_unix(&cert.expires_at)
            .ok_or_else(|| "Ngày hết hạn bản quyền không hợp lệ.".to_string())?;
        if now_unix_secs > exp_unix {
            return Err("Bản quyền ứng dụng đã hết hạn.".into());
        }
        if !cert.offline_until_utc.trim().is_empty() {
            let offline_unix = parse_utc_iso_unix(&cert.offline_until_utc)
                .ok_or_else(|| "Mốc thời gian offline bản quyền không hợp lệ.".to_string())?;
            if now_unix_secs > offline_unix {
                return Err("Đã hết thời gian chạy offline.".into());
            }
        }
    }
    NATIVE_LICENSE_FLAGS.store(flags, Ordering::SeqCst);
    NATIVE_LICENSE_ACTIVE.store(true, Ordering::SeqCst);
    Ok(())
}

pub fn clear_native_license() {
    NATIVE_LICENSE_ACTIVE.store(false, Ordering::SeqCst);
    NATIVE_LICENSE_FLAGS.store(0, Ordering::SeqCst);
}

pub fn is_native_license_active() -> bool {
    NATIVE_LICENSE_ACTIVE.load(Ordering::SeqCst)
}

pub fn get_native_license_flags() -> u32 {
    if !is_native_license_active() {
        return 0;
    }
    NATIVE_LICENSE_FLAGS.load(Ordering::SeqCst)
}

pub fn is_native_print_allowed() -> bool {
    (get_native_license_flags() & LICENSE_FLAG_PRINT) != 0
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn public_key_reconstructs_and_matches_fingerprint() {
        let mod_bytes = resolve_public_key_modulus().expect("modulus");
        assert_eq!(mod_bytes.len(), 256);
    }

    #[test]
    fn product_code_flags_match_tiers() {
        assert_eq!(product_code_flags("WMS"), Some(LICENSE_FLAG_WMS));
        assert_eq!(product_code_flags("WMS_ONLY"), Some(LICENSE_FLAG_WMS));
        assert_eq!(product_code_flags("WMS_POS"), Some(LICENSE_FLAG_WMS | LICENSE_FLAG_POS));
        assert_eq!(product_code_flags("WMS_PRINT"), Some(LICENSE_FLAG_WMS | LICENSE_FLAG_PRINT));
        assert_eq!(
            product_code_flags("WMS_DESKTOP"),
            Some(LICENSE_FLAG_WMS | LICENSE_FLAG_POS | LICENSE_FLAG_PRINT)
        );
        assert_eq!(product_code_flags("OTHER"), None);
    }

    #[test]
    fn rejects_unsigned_or_forged_certificate() {
        clear_native_license();
        let fake = r#"{"licenseKey":"FAKE-1234","customerName":"Test","productCode":"WMS_DESKTOP","machineId":"PC-1111-2222-3333-4444","expiresAt":"2099-12-31","issuedAtUtc":"2026-01-01T00:00:00Z","offlineUntilUtc":"2099-12-31T00:00:00Z","offlineGraceDays":7,"signature":"AAAA"}"#;
        let res = activate_native_license_v2(fake, "PC-1111-2222-3333-4444", "WMS_DESKTOP", 1767225600);
        assert!(res.is_err());
        assert!(!is_native_license_active());
        assert_eq!(get_native_license_flags(), 0);
    }
}
