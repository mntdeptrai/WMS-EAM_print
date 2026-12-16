use serde::{Deserialize, Serialize};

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
