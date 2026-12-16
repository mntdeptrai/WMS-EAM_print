use super::enums::{NodeCategory, SchemaBehavior};
use super::models::{
    NodeKindRegistry, WorkflowConnection, WorkflowDefinition, WorkflowNode, WorkflowNodeDescriptor,
};

pub const PORT_OUTPUT: &str = "output";
pub const PORT_CONNECTION: &str = "connection";

pub const KIND_MANUAL: &str = "manual";
pub const KIND_SCHEDULE: &str = "schedule";
pub const KIND_WATCH_FOLDER: &str = "watchFolder";
pub const KIND_DATA_SOURCE: &str = "dataSource";
pub const KIND_FOR_EACH_ROW: &str = "forEachRow";
pub const KIND_PARSE_DATA: &str = "parseData";
pub const KIND_FILTER: &str = "filter";
pub const KIND_IF_ELSE: &str = "ifElse";
pub const KIND_DELAY: &str = "delay";
pub const KIND_SET_VARIABLE: &str = "setVariable";
pub const KIND_LOOP: &str = "loop";
pub const KIND_BATCH_PRINT: &str = "batchPrint";
pub const KIND_COMBINE: &str = "combine";
pub const KIND_PRINT: &str = "print";
pub const KIND_EXPORT_PNG: &str = "exportPng";
pub const KIND_LOG: &str = "log";
pub const KIND_PRINT_DOCUMENTS: &str = "printDocuments";
pub const KIND_EXCEL: &str = "excel";
pub const KIND_SQL: &str = "sql";
pub const KIND_CSV: &str = "csv";
pub const KIND_TXT: &str = "txt";
pub const KIND_GOOGLE_SHEETS: &str = "googleSheets";
pub const KIND_HTTP_API: &str = "httpApi";
pub const KIND_SERIAL: &str = "serial";
pub const KIND_WATCH_SERIAL: &str = "watchSerial";
pub const KIND_SERIAL_CONNECTION: &str = "serialConnection";
pub const KIND_HTTP_CONNECTION: &str = "httpConnection";

pub const ALL_NODE_KINDS: &[&str] = &[
    KIND_MANUAL,
    KIND_SCHEDULE,
    KIND_WATCH_FOLDER,
    KIND_DATA_SOURCE,
    KIND_FOR_EACH_ROW,
    KIND_PARSE_DATA,
    KIND_FILTER,
    KIND_IF_ELSE,
    KIND_DELAY,
    KIND_SET_VARIABLE,
    KIND_LOOP,
    KIND_COMBINE,
    KIND_BATCH_PRINT,
    KIND_PRINT,
    KIND_EXPORT_PNG,
    KIND_LOG,
    KIND_PRINT_DOCUMENTS,
    KIND_EXCEL,
    KIND_SQL,
    KIND_CSV,
    KIND_TXT,
    KIND_GOOGLE_SHEETS,
    KIND_HTTP_API,
    KIND_SERIAL,
    KIND_WATCH_SERIAL,
    KIND_SERIAL_CONNECTION,
    KIND_HTTP_CONNECTION,
];

pub const SERIAL_RECORD_FIELDS: &[&str] = &["data", "hex", "length", "port", "receivedAt"];

pub const WATCH_FOLDER_RECORD_FIELDS: &[&str] = &[
    "filePath",
    "fileName",
    "directory",
    "extension",
    "changeType",
    "detectedAt",
];

pub const ALL_NODE_DESCRIPTORS: &[WorkflowNodeDescriptor] = &[
    WorkflowNodeDescriptor {
        r#type: KIND_MANUAL,
        kind: KIND_MANUAL,
        display_name: "Manual Trigger",
        category: NodeCategory::Trigger,
        is_trigger: true,
        is_connection: false,
        is_control_flow: false,
        has_input_port: false,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_SCHEDULE,
        kind: KIND_SCHEDULE,
        display_name: "Schedule",
        category: NodeCategory::Trigger,
        is_trigger: true,
        is_connection: false,
        is_control_flow: false,
        has_input_port: false,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_WATCH_FOLDER,
        kind: KIND_WATCH_FOLDER,
        display_name: "Watch Folder",
        category: NodeCategory::Trigger,
        is_trigger: true,
        is_connection: false,
        is_control_flow: false,
        has_input_port: false,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_WATCH_SERIAL,
        kind: KIND_WATCH_SERIAL,
        display_name: "Watch Serial (RS232)",
        category: NodeCategory::Trigger,
        is_trigger: true,
        is_connection: false,
        is_control_flow: false,
        has_input_port: false,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_DATA_SOURCE,
        kind: KIND_DATA_SOURCE,
        display_name: "Data Source",
        category: NodeCategory::Data,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_EXCEL,
        kind: KIND_EXCEL,
        display_name: "Excel",
        category: NodeCategory::Data,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: Some("read"),
    },
    WorkflowNodeDescriptor {
        r#type: KIND_SQL,
        kind: KIND_SQL,
        display_name: "SQL Database",
        category: NodeCategory::Data,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: Some("select"),
    },
    WorkflowNodeDescriptor {
        r#type: KIND_CSV,
        kind: KIND_CSV,
        display_name: "CSV",
        category: NodeCategory::Data,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: Some("read"),
    },
    WorkflowNodeDescriptor {
        r#type: KIND_TXT,
        kind: KIND_TXT,
        display_name: "Text File",
        category: NodeCategory::Data,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: Some("read"),
    },
    WorkflowNodeDescriptor {
        r#type: KIND_GOOGLE_SHEETS,
        kind: KIND_GOOGLE_SHEETS,
        display_name: "Google Sheets",
        category: NodeCategory::Data,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: Some("read"),
    },
    WorkflowNodeDescriptor {
        r#type: KIND_SERIAL,
        kind: KIND_SERIAL,
        display_name: "Serial (RS232)",
        category: NodeCategory::Data,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: Some("read"),
    },
    WorkflowNodeDescriptor {
        r#type: KIND_FOR_EACH_ROW,
        kind: KIND_FOR_EACH_ROW,
        display_name: "For Each Row",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: true,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_PARSE_DATA,
        kind: KIND_PARSE_DATA,
        display_name: "Parse Data",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_FILTER,
        kind: KIND_FILTER,
        display_name: "Filter",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_IF_ELSE,
        kind: KIND_IF_ELSE,
        display_name: "If-Else",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_DELAY,
        kind: KIND_DELAY,
        display_name: "Delay",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_SET_VARIABLE,
        kind: KIND_SET_VARIABLE,
        display_name: "Set Variable",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesVariable,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_LOOP,
        kind: KIND_LOOP,
        display_name: "Loop",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: true,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_COMBINE,
        kind: KIND_COMBINE,
        display_name: "Combine",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_BATCH_PRINT,
        kind: KIND_BATCH_PRINT,
        display_name: "Batch Print",
        category: NodeCategory::Transform,
        is_trigger: false,
        is_connection: false,
        is_control_flow: true,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_PRINT,
        kind: KIND_PRINT,
        display_name: "Print",
        category: NodeCategory::Action,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_EXPORT_PNG,
        kind: KIND_EXPORT_PNG,
        display_name: "Export PNG",
        category: NodeCategory::Action,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_LOG,
        kind: KIND_LOG,
        display_name: "Log",
        category: NodeCategory::Action,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::PassThrough,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_HTTP_API,
        kind: KIND_HTTP_API,
        display_name: "HTTP API",
        category: NodeCategory::Action,
        is_trigger: false,
        is_connection: false,
        is_control_flow: false,
        has_input_port: true,
        schema_behavior: SchemaBehavior::ProducesFields,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_PRINT_DOCUMENTS,
        kind: KIND_PRINT_DOCUMENTS,
        display_name: "Print Documents",
        category: NodeCategory::Connection,
        is_trigger: false,
        is_connection: true,
        is_control_flow: false,
        has_input_port: false,
        schema_behavior: SchemaBehavior::None,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_SERIAL_CONNECTION,
        kind: KIND_SERIAL_CONNECTION,
        display_name: "Serial Connection",
        category: NodeCategory::Connection,
        is_trigger: false,
        is_connection: true,
        is_control_flow: false,
        has_input_port: false,
        schema_behavior: SchemaBehavior::None,
        default_operation: None,
    },
    WorkflowNodeDescriptor {
        r#type: KIND_HTTP_CONNECTION,
        kind: KIND_HTTP_CONNECTION,
        display_name: "HTTP Connection",
        category: NodeCategory::Connection,
        is_trigger: false,
        is_connection: true,
        is_control_flow: false,
        has_input_port: false,
        schema_behavior: SchemaBehavior::None,
        default_operation: None,
    },
];

pub struct DefaultNodeKindRegistry;

impl NodeKindRegistry for DefaultNodeKindRegistry {
    fn get(&self, node_type: &str) -> Option<&'static WorkflowNodeDescriptor> {
        find_node_descriptor(node_type)
    }

    fn all(&self) -> &'static [WorkflowNodeDescriptor] {
        ALL_NODE_DESCRIPTORS
    }
}

pub fn find_node_descriptor(node_type: &str) -> Option<&'static WorkflowNodeDescriptor> {
    ALL_NODE_DESCRIPTORS
        .iter()
        .find(|d| d.r#type.eq_ignore_ascii_case(node_type))
}

pub fn is_connection_edge(
    connection: &WorkflowConnection,
    definition: &WorkflowDefinition,
) -> bool {
    let Some(node) = definition
        .nodes
        .iter()
        .find(|n| n.id == connection.from_node_id)
    else {
        return false;
    };
    find_node_descriptor(&node.r#type).is_some_and(|d| d.is_connection)
}

const COMBOBOX_PREFIX: &str = "System.Windows.Controls.ComboBoxItem: ";

pub fn normalize_parameter_string(value: Option<&str>) -> Option<String> {
    let raw = value?;
    if raw.trim().is_empty() {
        return Some(raw.to_string());
    }
    let stripped = raw.strip_prefix(COMBOBOX_PREFIX).unwrap_or(raw);
    if stripped.eq_ignore_ascii_case("Warn") {
        return Some("Warning".to_string());
    }
    if stripped.eq_ignore_ascii_case("Low") {
        return Some("Normal".to_string());
    }
    Some(stripped.to_string())
}

pub fn normalize_node(node: &mut WorkflowNode) {
    if node.parameters.is_none() {
        return;
    }
    if let Some(exec) = &mut node.execution
        && let Some(normalized) = normalize_parameter_string(Some(&exec.on_error))
    {
        exec.on_error = normalized;
    }
}
