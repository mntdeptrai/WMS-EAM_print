use super::enums::*;
use crate::data_sources::DataSourceConfig;
use crate::primitives::{ColorArgb, RectMm};
use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct CounterSequenceSettings {
    pub pad_length: i32,
    pub method: CounterSequenceMethod,
    pub lowercase: bool,
    pub preserve_width: bool,
    pub every: i32,
    pub reset_after: i32,
    pub underflow: CounterUnderflowBehavior,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct FontSpec {
    pub family: String,
    pub size_pt: f64,
    pub bold: bool,
    pub italic: bool,
    pub underline: bool,
}

impl Default for FontSpec {
    fn default() -> Self {
        Self {
            family: "Arial".to_string(),
            size_pt: 10.0,
            bold: false,
            italic: false,
            underline: false,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct Layer {
    pub id: String,
    pub name: Option<String>,
    pub visible: bool,
    pub locked: bool,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LabelObjectDataSource {
    pub counter_start_source: Option<Box<LabelObjectDataSource>>,
    pub counter_step_source: Option<Box<LabelObjectDataSource>>,
    pub data_type: LabelObjectDataType,
    pub counter_start_at_print: bool,
    pub counter_enabled: bool,
    pub counter_every: i32,
    pub counter_reset_after: i32,
    pub has_counter: bool,
    pub use_grouping: bool,
    pub trim_trailing_zeros: bool,
    pub hide_zero: bool,
    pub decimal_separator: String,
    pub group_separator: String,
    pub currency_symbol: String,
    pub negative_pattern: i32,
    pub currency_positive_pattern: i32,
    pub currency_negative_pattern: i32,
    pub rounding: MidpointRounding,
    pub counter_decrement: bool,
    pub counter_method: CounterSequenceMethod,
    pub counter_lowercase: bool,
    pub counter_preserve_width: bool,
    pub counter_underflow: CounterUnderflowBehavior,
    pub format: String,
    pub counter_start: i64,
    pub counter_step: i64,
    pub pad_length: i32,
    pub decimal_places: i32,
    pub culture_name: String,
    pub prefix: String,
    pub suffix: String,
    pub character_filter_mode: CharacterFilterMode,
    pub character_filter_characters: String,
    pub character_case_conversion: CharacterCaseConversion,
    pub search_text: String,
    pub replacement_text: String,
    pub search_match_case: bool,
    pub id: String,
    pub name: Option<String>,
    pub index: i32,
    pub kind: LabelObjectDataSourceKind,
    pub value: Option<String>,
    pub parameter_name: Option<String>,
    pub field_name: Option<String>,
    pub reference_object_id: Option<String>,
}

impl LabelObjectDataSource {
    pub fn display_name(&self) -> String {
        if let Some(name) = &self.name {
            let trimmed = name.trim();
            if !trimmed.is_empty() {
                return trimmed.to_string();
            }
        }
        format!("Source {}", self.index + 1)
    }
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LabelObjectBase {
    pub id: String,
    pub name: Option<String>,
    pub bounds: RectMm,
    pub rotation_deg: f64,
    pub locked: bool,
    pub visible: bool,
    pub z_index: i32,
    pub binding: Option<String>,
    pub use_source_data_types: bool,
    pub data_sources: Vec<LabelObjectDataSource>,
    pub anchor: AnchorPoint,
    pub layer_id: Option<String>,
    pub group_id: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TextObject {
    #[serde(flatten)]
    pub base: LabelObjectBase,
    pub content: String,
    pub font: FontSpec,
    pub horizontal_alignment: TextAlignment,
    pub foreground: ColorArgb,
    pub background: ColorArgb,
    pub multi_line: bool,
    pub last_multiline_width_mm: f64,
    pub word_wrap: bool,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct BarcodeObject {
    #[serde(flatten)]
    pub base: LabelObjectBase,
    pub symbology: BarcodeSymbology,
    pub value: String,
    pub x_dimension_mm: f64,
    pub data_bar_variant: DataBarVariant,
    pub gs1_hri_template: Gs1HriTemplate,
    pub ean_add_on: EanAddOnMode,
    pub ean_add_on_value: String,
    pub qr_error_correction: QrErrorCorrection,
    pub qr_mode: QrMode,
    pub qr_mask: i32,
    pub qr_version: i32,
    pub show_text: bool,
    pub human_readable_text: Option<String>,
    pub human_readable_font: FontSpec,
    pub human_readable_position: HumanReadablePosition,
    pub human_readable_alignment: HumanReadableAlignment,
    pub human_readable_multi_line: bool,
    pub last_human_readable_multiline_width_mm: f64,
    pub show_check_digit: bool,
    pub human_readable_offset_mm: f64,
    pub show_guard_bars: bool,
    pub guard_bar_height_ratio: f64,
    pub guard_bar_extension_mm: f64,
    pub guard_bar_width_ratio: f64,
    pub guard_bar_extension: GuardBarExtension,
    pub show_bearer_bars: bool,
    pub bearer_bar_thickness_mm: f64,
    pub pdf417_error_correction: i32,
    pub pdf417_columns: i32,
    pub pdf417_rows: i32,
    pub pdf417_row_height: i32,
    pub pdf417_compact: bool,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct CounterObject {
    #[serde(flatten)]
    pub base: LabelObjectBase,
    pub start: i64,
    pub step: i64,
    pub pad_length: i32,
    pub prefix: String,
    pub suffix: String,
    pub font: FontSpec,
    pub foreground: ColorArgb,
    pub background: ColorArgb,
    pub horizontal_alignment: TextAlignment,
    pub multi_line: bool,
    pub last_multiline_width_mm: f64,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct DateTimeObject {
    #[serde(flatten)]
    pub base: LabelObjectBase,
    pub format: String,
    pub font: FontSpec,
    pub foreground: ColorArgb,
    pub background: ColorArgb,
    pub horizontal_alignment: TextAlignment,
    pub multi_line: bool,
    pub last_multiline_width_mm: f64,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ImageObject {
    #[serde(flatten)]
    pub base: LabelObjectBase,
    pub file_path: Option<String>,
    pub embedded_data: Option<Vec<u8>>,
    pub embedded: bool,
    pub is_placeholder: bool,
    pub root_path: Option<String>,
    pub missing_image: MissingImageMode,
    pub stretch: ImageStretchMode,
    pub show_border: bool,
    pub border_thickness_mm: f64,
    pub border_color: ColorArgb,
    pub corner_radius_mm: f64,
    pub effect: ImageColorEffect,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ShapeObject {
    #[serde(flatten)]
    pub base: LabelObjectBase,
    pub kind: ShapeKind,
    pub stroke_thickness_mm: f64,
    pub stroke: ColorArgb,
    pub fill: ColorArgb,
    pub line_flipped: bool,
    pub corner_radius_top_left_mm: f64,
    pub corner_radius_top_right_mm: f64,
    pub corner_radius_bottom_right_mm: f64,
    pub corner_radius_bottom_left_mm: f64,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TableCellSpan {
    pub row: i32,
    pub column: i32,
    pub row_span: i32,
    pub column_span: i32,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TableObject {
    #[serde(flatten)]
    pub base: LabelObjectBase,
    pub row_count: i32,
    pub column_count: i32,
    pub border_thickness_mm: f64,
    pub border_color: ColorArgb,
    pub outer_border_thickness_mm: f64,
    pub show_header_row: bool,
    pub header_background: ColorArgb,
    pub cell_padding_mm: f64,
    pub column_widths_mm: Option<Vec<f64>>,
    pub row_heights_mm: Option<Vec<f64>>,
    pub merged_cells: Vec<TableCellSpan>,
    pub corner_radius_top_left_mm: f64,
    pub corner_radius_top_right_mm: f64,
    pub corner_radius_bottom_right_mm: f64,
    pub corner_radius_bottom_left_mm: f64,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(tag = "ObjectType")]
pub enum LabelObject {
    Text(TextObject),
    Barcode(BarcodeObject),
    Counter(CounterObject),
    DateTime(DateTimeObject),
    Image(ImageObject),
    Shape(ShapeObject),
    Table(TableObject),
}

impl LabelObject {
    pub fn base(&self) -> &LabelObjectBase {
        match self {
            Self::Text(v) => &v.base,
            Self::Barcode(v) => &v.base,
            Self::Counter(v) => &v.base,
            Self::DateTime(v) => &v.base,
            Self::Image(v) => &v.base,
            Self::Shape(v) => &v.base,
            Self::Table(v) => &v.base,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LabelPaper {
    pub width_mm: f64,
    pub height_mm: f64,
    pub orientation: LabelOrientation,
    pub margin_top_mm: f64,
    pub margin_bottom_mm: f64,
    pub margin_left_mm: f64,
    pub margin_right_mm: f64,
    pub columns: i32,
    pub rows: i32,
    pub gap_x_mm: f64,
    pub gap_y_mm: f64,
    pub print_border: bool,
    pub border_style: LabelBorderStyle,
    pub border_thickness_mm: f64,
    pub border_radius_mm: f64,
    pub start_corner: PrintStartCorner,
    pub direction: PrintDirection,
}

impl LabelPaper {
    pub fn label_width_mm(&self) -> f64 {
        let cols = self.columns.max(1) as f64;
        ((self.width_mm
            - self.margin_left_mm
            - self.margin_right_mm
            - self.gap_x_mm * (cols - 1.0))
            / cols)
            .max(0.0)
    }

    pub fn label_height_mm(&self) -> f64 {
        let rows = self.rows.max(1) as f64;
        ((self.height_mm
            - self.margin_top_mm
            - self.margin_bottom_mm
            - self.gap_y_mm * (rows - 1.0))
            / rows)
            .max(0.0)
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct RfidTemplateConfig {
    pub enabled: bool,
    pub target_driver_type: PrinterDriverType,
    pub memory_bank: RfidMemoryBank,
    pub payload_source: RfidPayloadSource,
    pub payload_field: String,
    pub payload_parameter: Option<String>,
    pub static_payload: Option<String>,
    pub static_payload_encoding: RfidPayloadEncoding,
    pub word_offset: i32,
    pub override_protocol_control: bool,
    pub read_write_position_dots: i32,
    pub void_on_error_length_dots: i32,
    pub retry_count: i32,
    pub on_error_action: RfidErrorAction,
    pub verify_after_write: bool,
    pub lock_after_write: bool,
    pub access_password: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LabelTemplate {
    pub version: String,
    pub name: Option<String>,
    pub paper: LabelPaper,
    pub data_source: Option<DataSourceConfig>,
    pub rfid: Option<RfidTemplateConfig>,
    pub objects: Vec<LabelObject>,
    pub layers: Vec<Layer>,
}

#[derive(Debug, Clone, PartialEq, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LabelDocument {
    pub version: String,
    pub templates: Vec<LabelTemplate>,
}

pub trait TemplateRepository {
    fn load(&self, path: &str) -> Result<LabelDocument, String>;
    fn save(&self, path: &str, document: &LabelDocument) -> Result<(), String>;
}
