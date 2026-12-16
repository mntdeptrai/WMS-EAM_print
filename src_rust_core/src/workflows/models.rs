use super::enums::*;
use crate::data_sources::{
    DataSourceConfig, FieldMap, GoogleSheetsConnectionInfo, SerialConnectionInfo,
    SqlConnectionInfo, SqlParameterBinding,
};
use serde::{Deserialize, Serialize};
use serde_json::{Map, Value};

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowHttpHeaderEntry {
    pub key: String,
    pub value: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct NodeExecutionPolicy {
    pub max_retries: i32,
    pub retry_delay_ms: i32,
    pub on_error: String,
}

impl Default for NodeExecutionPolicy {
    fn default() -> Self {
        Self {
            max_retries: 0,
            retry_delay_ms: 1000,
            on_error: "Stop".to_string(),
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct OutputAggregate {
    pub function: AggregateFunction,
    pub source_path: Option<String>,
    pub output_name: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct OutputFieldSelection {
    pub target_path: String,
    pub source_kind: String,
    pub value: Option<String>,
    pub trim: bool,
    pub replace_old: Option<String>,
    pub replace_new: Option<String>,
    pub target_type: String,
    pub culture: String,
    pub date_format: Option<String>,
    pub required: bool,
    pub on_error: String,
    pub default_value: Option<String>,
    pub source_path: String,
    pub output_name: Option<String>,
    pub include: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct OutputMappingConfig {
    pub keep_other_fields: bool,
    pub mode: OutputMappingMode,
    pub fields: Vec<OutputFieldSelection>,
    pub aggregates: Vec<OutputAggregate>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TextFieldDefinition {
    pub name: String,
    pub index: i32,
    pub length: i32,
    pub r#type: String,
    pub culture: String,
    pub date_format: Option<String>,
    pub required: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TextParsingConfig {
    pub mode: String,
    pub encoding: String,
    pub delimiter: String,
    pub quote: String,
    pub pattern: String,
    pub fields: Vec<TextFieldDefinition>,
    pub on_error: String,
    pub sample: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SerialCommandPart {
    pub kind: String,
    pub value: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct KeyedTableParametersBase {
    pub column_mappings: Vec<FieldMap>,
    pub key_column: Option<String>,
    pub key_value_path: Option<String>,
    pub max_rows: Option<i32>,
    pub mapping_mode: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SerialParametersBase {
    pub parsing: Option<TextParsingConfig>,
    pub data_format: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct CombineParameters {
    pub mode: String,
    pub key_field: Option<String>,
    pub primary_input: i32,
    pub wait_for_input: i32,
    pub input_count: i32,
    pub drop_unmatched: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct CsvNodeParameters {
    pub file_path: Option<String>,
    pub delimiter: String,
    pub has_header_row: bool,
    pub encoding_name: Option<String>,
    pub infer_types: bool,
    pub write_mode: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct DataSourceParameters {
    pub source: Option<DataSourceConfig>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct DelayParameters {
    pub delay_seconds: i32,
    pub delay_milliseconds: i32,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ExcelNodeParameters {
    #[serde(flatten)]
    pub base: KeyedTableParametersBase,
    pub file_path: Option<String>,
    pub sheet_name: Option<String>,
    pub has_header_row: bool,
    pub create_if_missing: bool,
    pub update_all_matches: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ExportPngParameters {
    pub export_folder: Option<String>,
    pub export_dpi: i32,
    pub export_file_name_pattern: Option<String>,
    pub image_format: Option<String>,
    pub overwrite_existing: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct FilterParameters {
    pub filter_field: Option<String>,
    pub filter_operator: Option<String>,
    pub filter_value: Option<String>,
    pub case_sensitive: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GoogleSheetsNodeParameters {
    #[serde(flatten)]
    pub base: KeyedTableParametersBase,
    pub connection: Option<GoogleSheetsConnectionInfo>,
    pub sheet_name: Option<String>,
    pub has_header_row: bool,
    pub create_if_missing: bool,
    pub update_all_matches: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct HttpApiParameters {
    pub url: String,
    pub http_method: String,
    pub headers: Vec<WorkflowHttpHeaderEntry>,
    pub body: Option<String>,
    pub content_type: String,
    pub json_root_path: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct HttpConnectionParameters {
    pub base_url: String,
    pub auth_type: String,
    pub auth_username: Option<String>,
    pub auth_password: Option<String>,
    pub auth_token: Option<String>,
    pub auth_api_key: Option<String>,
    pub auth_credentials_encrypted: bool,
    pub auth_api_key_header: String,
    pub timeout_seconds: i32,
    pub default_headers: Vec<WorkflowHttpHeaderEntry>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct IfElseParameters {
    pub if_field: Option<String>,
    pub if_operator: Option<String>,
    pub if_value: Option<String>,
    pub case_sensitive: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LogParameters {
    pub log_level: Option<String>,
    pub log_message: Option<String>,
    pub log_destination: Option<String>,
    pub log_file_path: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LoopParameters {
    pub loop_count: i32,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ManualParameters {}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ParseDataParameters {
    pub source_path: String,
    pub parsing: TextParsingConfig,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct PrintDocumentsParameters {
    pub template_file_path: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct PrintParameters {
    pub printer_name: Option<String>,
    pub copies: Option<String>,
    pub print_quality: Option<String>,
    pub collate: bool,
    pub record_selection: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ScheduleParameters {
    pub interval: Option<String>,
    pub schedule_mode: Option<String>,
    pub cron_expression: Option<String>,
    pub local_time: Option<String>,
    pub time_zone_id: Option<String>,
    pub week_days: Vec<i32>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SerialConnectionParameters {
    pub start_marker: String,
    pub max_frame_bytes: i32,
    pub connection: Option<SerialConnectionInfo>,
    pub frame_mode: String,
    pub terminator: String,
    pub fixed_length: i32,
    pub silence_ms: i32,
    pub keep_open: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SerialNodeParameters {
    #[serde(flatten)]
    pub base: SerialParametersBase,
    pub for_each_record: bool,
    pub preserve_input: bool,
    pub command_parts: Vec<SerialCommandPart>,
    pub command_encoding: String,
    pub command_terminator: Option<String>,
    pub command: Option<String>,
    pub command_format: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SetVariableParameters {
    pub variable_name: Option<String>,
    pub variable_value: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct SqlNodeParameters {
    #[serde(flatten)]
    pub base: KeyedTableParametersBase,
    pub connection: Option<SqlConnectionInfo>,
    pub table: Option<String>,
    pub query_text: Option<String>,
    pub is_advanced_query: bool,
    pub parameters: Vec<SqlParameterBinding>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TxtNodeParameters {
    pub file_path: Option<String>,
    pub encoding_name: Option<String>,
    pub line_ending: String,
    pub trim_lines: bool,
    pub skip_empty_lines: bool,
    pub field_name: String,
    pub write_mode: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WatchFolderParameters {
    pub watch_folder_path: Option<String>,
    pub file_filter: Option<String>,
    pub include_subdirectories: bool,
    pub max_concurrent_runs: i32,
    pub file_ready_delay_ms: i32,
    pub queue_capacity: i32,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WatchSerialParameters {
    #[serde(flatten)]
    pub base: SerialParametersBase,
    pub transaction_mode: String,
    pub transaction_frame_count: i32,
    pub transaction_start_marker: String,
    pub transaction_end_marker: String,
    pub transaction_separator: String,
    pub transaction_silence_ms: i32,
    pub transaction_timeout_ms: i32,
    pub max_transaction_bytes: i32,
    pub max_transaction_frames: i32,
    pub queue_capacity: i32,
    pub queue_byte_limit: i64,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(tag = "$type")]
pub enum WorkflowNodeParameters {
    Combine(CombineParameters),
    Csv(CsvNodeParameters),
    DataSource(Box<DataSourceParameters>),
    Delay(DelayParameters),
    Excel(ExcelNodeParameters),
    ExportPng(ExportPngParameters),
    Filter(FilterParameters),
    GoogleSheets(GoogleSheetsNodeParameters),
    HttpApi(HttpApiParameters),
    HttpConnection(HttpConnectionParameters),
    IfElse(IfElseParameters),
    Log(LogParameters),
    Loop(LoopParameters),
    Manual(ManualParameters),
    ParseData(ParseDataParameters),
    PrintDocuments(PrintDocumentsParameters),
    Print(PrintParameters),
    Schedule(ScheduleParameters),
    SerialConnection(SerialConnectionParameters),
    Serial(SerialNodeParameters),
    SetVariable(SetVariableParameters),
    Sql(SqlNodeParameters),
    Txt(TxtNodeParameters),
    WatchFolder(WatchFolderParameters),
    WatchSerial(WatchSerialParameters),
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowConnection {
    pub from_node_id: String,
    pub from_port: String,
    pub to_node_id: String,
    pub to_port: String,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowNode {
    pub id: String,
    pub r#type: String,
    pub operation: Option<String>,
    pub label: Option<String>,
    pub note: Option<String>,
    pub x: f64,
    pub y: f64,
    pub parameters: Option<WorkflowNodeParameters>,
    pub output: Option<OutputMappingConfig>,
    pub input: Option<OutputMappingConfig>,
    pub execution: Option<NodeExecutionPolicy>,
    pub enabled: bool,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowDefinition {
    pub schema_version: i32,
    pub id: String,
    pub name: String,
    pub template_file_path: String,
    pub nodes: Vec<WorkflowNode>,
    pub connections: Vec<WorkflowConnection>,
    pub enabled: bool,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowPortDescriptor {
    pub name: String,
    pub display_label: String,
    pub accent_color: Option<String>,
    pub always_fires: bool,
    pub connection_type: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowNodeDescriptor {
    pub r#type: &'static str,
    pub kind: &'static str,
    pub display_name: &'static str,
    pub category: NodeCategory,
    pub is_trigger: bool,
    pub is_connection: bool,
    pub is_control_flow: bool,
    pub has_input_port: bool,
    pub schema_behavior: SchemaBehavior,
    pub default_operation: Option<&'static str>,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowRecord {
    pub name: String,
    pub index: Option<i32>,
    pub data: Map<String, Value>,
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct WorkflowValidationEntry {
    pub message: String,
    pub node_id: Option<String>,
    pub is_warning: bool,
}

pub trait WorkflowRepository {
    fn load(&self, id: &str) -> Result<WorkflowDefinition, String>;
    fn save(&self, definition: &WorkflowDefinition) -> Result<(), String>;
    fn list_ids(&self) -> Result<Vec<String>, String>;
}

pub trait NodeKindRegistry {
    fn get(&self, node_type: &str) -> Option<&'static WorkflowNodeDescriptor>;
    fn all(&self) -> &'static [WorkflowNodeDescriptor];
}
