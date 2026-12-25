#![deny(unsafe_code)]

pub mod data_sources;
pub mod diagnostics;
pub mod ffi;
pub mod labels;
pub mod licensing;
pub mod primitives;
pub mod workflows;

#[cfg(test)]
mod tests {
    use crate::data_sources::{SerialFrameBuffer, SerialFraming, canonical, format, parse};
    use crate::diagnostics;
    use crate::labels::{
        AnchorPoint, CharacterCaseConversion, CharacterFilterMode, CounterSequenceMethod,
        CounterSequenceSettings, CounterUnderflowBehavior, LabelObjectDataSource, apply_transforms,
        counter_sequence_index, counter_value_at, format_counter, get_reference_point,
        resize_from_anchor, to_binding,
    };
    use crate::licensing::{LicenseErrorCode, LicenseInfo, LicenseValidationResult};
    use crate::primitives::{APP_NAME, ColorArgb, RectMm, SizeMm};
    use crate::workflows::{
        ALL_NODE_DESCRIPTORS, WorkflowConnection, WorkflowDefinition, WorkflowNode,
        find_node_descriptor, is_connection_edge, normalize_parameter_string,
    };

    #[test]
    fn primitives_and_diagnostics() {
        assert_eq!(APP_NAME, "WMS_EAM");
        assert_eq!(ColorArgb::BLACK, ColorArgb::new(255, 0, 0, 0));
        assert_eq!(SizeMm::new(10.0, 20.0).width, 10.0);
        assert_eq!(diagnostics::BARCODE_RENDER_FAILED, "RENDER-0001");
    }

    #[test]
    fn licensing_dtos() {
        let info = LicenseInfo {
            license_id: "LIC-1".into(),
            customer: "ACME".into(),
            machine_id: "M1".into(),
            created_at: "2026-01-01".into(),
            expire_date: "2026-01-20".into(),
            features: vec!["pro".into()],
        };
        assert!(info.is_expiring_soon_on(100, 115));
        assert!(!info.is_expired_on(100, 115));
        let valid = LicenseValidationResult::valid(info);
        assert!(valid.is_valid);
        let invalid = LicenseValidationResult::invalid(LicenseErrorCode::Expired, None);
        assert!(!invalid.is_valid);
    }

    #[test]
    fn data_sources_codec_and_framing() {
        assert_eq!(canonical(Some("HEX")), "hex");
        let bytes = parse("A\\r\\n\\x02", Some("ascii")).unwrap();
        assert_eq!(format(&bytes, Some("hex")), "41 0D 0A 02");

        let framing = SerialFraming {
            mode: "startEnd".into(),
            start_bytes: Some(vec![0x02]),
            terminator_bytes: Some(vec![0x03]),
            max_frame_bytes: 16,
            ..Default::default()
        };
        let mut buf = SerialFrameBuffer::new();
        buf.append(&[0xFF, 0x02, b'O', b'K', 0x03], 100);
        assert_eq!(buf.try_read(&framing, 100).unwrap(), Some(b"OK".to_vec()));
    }

    #[test]
    fn labels_anchor_counter_and_transforms() {
        let r = RectMm::new(10.0, 20.0, 30.0, 40.0);
        assert_eq!(
            get_reference_point(r, AnchorPoint::MiddleCenter),
            (25.0, 40.0)
        );
        assert_eq!(
            resize_from_anchor(r, AnchorPoint::BottomRight, 10.0, 10.0),
            RectMm::new(30.0, 50.0, 10.0, 10.0)
        );

        let settings = CounterSequenceSettings {
            pad_length: 3,
            method: CounterSequenceMethod::Numeric,
            lowercase: false,
            preserve_width: false,
            every: 2,
            reset_after: 5,
            underflow: CounterUnderflowBehavior::Wrap,
        };
        assert_eq!(counter_sequence_index(settings, 4), 2);
        assert_eq!(counter_value_at(settings, 1, 5, true, 1).unwrap(), 996);
        assert_eq!(format_counter(settings, 7), "007");
        assert_eq!(to_binding(" qty "), "@qty");

        let ds = LabelObjectDataSource {
            search_text: "foo".into(),
            replacement_text: "bar".into(),
            character_filter_mode: CharacterFilterMode::AlphaOnly,
            character_case_conversion: CharacterCaseConversion::Uppercase,
            prefix: "[".into(),
            suffix: "]".into(),
            ..Default::default()
        };
        assert_eq!(apply_transforms(&ds, Some("FOO123"), false), "[BAR]");
    }

    #[test]
    fn workflows_registry_and_normalizer() {
        assert_eq!(ALL_NODE_DESCRIPTORS.len(), 27);
        assert!(
            find_node_descriptor("httpConnection")
                .unwrap()
                .is_connection
        );
        assert_eq!(
            normalize_parameter_string(Some("System.Windows.Controls.ComboBoxItem: Warn")),
            Some("Warning".into())
        );

        let def = WorkflowDefinition {
            nodes: vec![WorkflowNode {
                id: "n1".into(),
                r#type: "serialConnection".into(),
                ..Default::default()
            }],
            ..Default::default()
        };
        let conn = WorkflowConnection {
            from_node_id: "n1".into(),
            from_port: "connection".into(),
            to_node_id: "n2".into(),
            to_port: "connection".into(),
        };
        assert!(is_connection_edge(&conn, &def));
    }
}
