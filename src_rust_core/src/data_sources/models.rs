use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default, Serialize, Deserialize)]
pub enum DataSourceType {
    #[default]
    Manual,
    Excel,
    Csv,
    SqlServer,
    HttpApi,
    GoogleSheets,
    PostgreSql,
    Sqlite,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct FieldMap {
    pub source_field: String,
    pub target_column: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SqlParameterBinding {
    pub name: String,
    pub value_template: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Hash, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GoogleSpreadsheetRef {
    pub id: String,
    pub name: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GoogleSheetsConnectionInfo {
    pub spreadsheet_id: Option<String>,
    pub auth_mode: String,
    pub credentials_file_path: Option<String>,
    pub api_key: Option<String>,
    pub account_email: Option<String>,
}

impl Default for GoogleSheetsConnectionInfo {
    fn default() -> Self {
        Self {
            spreadsheet_id: None,
            auth_mode: "oauth".to_string(),
            credentials_file_path: None,
            api_key: None,
            account_email: None,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct HttpHeaderEntry {
    pub name: String,
    pub value: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct HttpConnectionSettings {
    pub base_url: String,
    pub auth_type: String,
    pub auth_username: Option<String>,
    pub auth_password: Option<String>,
    pub auth_token: Option<String>,
    pub auth_api_key: Option<String>,
    pub auth_api_key_header: String,
    pub timeout_seconds: i32,
    pub default_headers: Vec<HttpHeaderEntry>,
}

impl Default for HttpConnectionSettings {
    fn default() -> Self {
        Self {
            base_url: String::new(),
            auth_type: "none".to_string(),
            auth_username: None,
            auth_password: None,
            auth_token: None,
            auth_api_key: None,
            auth_api_key_header: "X-API-Key".to_string(),
            timeout_seconds: 30,
            default_headers: Vec::new(),
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SerialConnectionInfo {
    pub port_name: Option<String>,
    pub baud_rate: i32,
    pub data_bits: i32,
    pub parity: String,
    pub stop_bits: String,
    pub handshake: String,
    pub dtr_enable: bool,
    pub rts_enable: bool,
    pub read_timeout_ms: i32,
    pub write_timeout_ms: i32,
}

impl Default for SerialConnectionInfo {
    fn default() -> Self {
        Self {
            port_name: None,
            baud_rate: 9600,
            data_bits: 8,
            parity: "None".to_string(),
            stop_bits: "One".to_string(),
            handshake: "None".to_string(),
            dtr_enable: false,
            rts_enable: false,
            read_timeout_ms: 5000,
            write_timeout_ms: 5000,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SerialFraming {
    pub mode: String,
    pub terminator_bytes: Option<Vec<u8>>,
    pub fixed_length: i32,
    pub silence_ms: i32,
    pub start_bytes: Option<Vec<u8>>,
    pub max_frame_bytes: i32,
}

impl Default for SerialFraming {
    fn default() -> Self {
        Self {
            mode: "terminator".to_string(),
            terminator_bytes: None,
            fixed_length: 0,
            silence_ms: 200,
            start_bytes: None,
            max_frame_bytes: 65536,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SqlConnectionInfo {
    pub file_path: Option<String>,
    pub provider: String,
    pub server: Option<String>,
    pub port: Option<i32>,
    pub database: Option<String>,
    pub use_windows_auth: bool,
    pub username: Option<String>,
    pub password: Option<String>,
    pub credentials_encrypted: bool,
    pub connection_string: Option<String>,
    pub command_timeout_seconds: i32,
    pub use_transaction: bool,
}

impl Default for SqlConnectionInfo {
    fn default() -> Self {
        Self {
            file_path: None,
            provider: "sqlserver".to_string(),
            server: None,
            port: None,
            database: None,
            use_windows_auth: false,
            username: None,
            password: None,
            credentials_encrypted: false,
            connection_string: None,
            command_timeout_seconds: 30,
            use_transaction: false,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct DataSourceConfig {
    pub r#type: DataSourceType,
    pub file_path: Option<String>,
    pub sheet_name: Option<String>,
    pub connection_string: Option<String>,
    pub server: Option<String>,
    pub port: Option<i32>,
    pub use_windows_auth: bool,
    pub username: Option<String>,
    pub password: Option<String>,
    pub store_credentials: bool,
    pub credentials_encrypted: bool,
    pub database: Option<String>,
    pub table: Option<String>,
    pub query: Option<String>,
    pub is_advanced_query: bool,
    pub http_url: Option<String>,
    pub http_method: Option<String>,
    pub http_headers: Option<String>,
    pub http_body: Option<String>,
    pub http_content_type: Option<String>,
    pub http_auth_type: Option<String>,
    pub http_auth_value: Option<String>,
    pub http_auth_value_encrypted: bool,
    pub http_json_root_path: Option<String>,
    pub http_timeout_seconds: i32,
    pub google_spreadsheet_id: Option<String>,
    pub google_auth_mode: Option<String>,
    pub google_credentials_file_path: Option<String>,
    pub google_api_key: Option<String>,
    pub google_account_email: Option<String>,
    pub column_map: BTreeMap<String, String>,
    pub selected_records: Option<String>,
}

impl Default for DataSourceConfig {
    fn default() -> Self {
        Self {
            r#type: DataSourceType::Manual,
            file_path: None,
            sheet_name: None,
            connection_string: None,
            server: None,
            port: None,
            use_windows_auth: false,
            username: None,
            password: None,
            store_credentials: false,
            credentials_encrypted: false,
            database: None,
            table: None,
            query: None,
            is_advanced_query: false,
            http_url: None,
            http_method: None,
            http_headers: None,
            http_body: None,
            http_content_type: None,
            http_auth_type: None,
            http_auth_value: None,
            http_auth_value_encrypted: false,
            http_json_root_path: None,
            http_timeout_seconds: 30,
            google_spreadsheet_id: None,
            google_auth_mode: None,
            google_credentials_file_path: None,
            google_api_key: None,
            google_account_email: None,
            column_map: BTreeMap::new(),
            selected_records: None,
        }
    }
}
