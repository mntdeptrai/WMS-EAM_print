use super::enums::*;
use super::models::*;
use crate::primitives::RectMm;
use std::collections::HashSet;

pub fn get_reference_x(bounds: RectMm, anchor: AnchorPoint) -> f64 {
    match anchor {
        AnchorPoint::TopCenter | AnchorPoint::MiddleCenter | AnchorPoint::BottomCenter => {
            bounds.x + bounds.width / 2.0
        }
        AnchorPoint::TopRight | AnchorPoint::MiddleRight | AnchorPoint::BottomRight => {
            bounds.x + bounds.width
        }
        _ => bounds.x,
    }
}

pub fn get_reference_y(bounds: RectMm, anchor: AnchorPoint) -> f64 {
    match anchor {
        AnchorPoint::MiddleLeft | AnchorPoint::MiddleCenter | AnchorPoint::MiddleRight => {
            bounds.y + bounds.height / 2.0
        }
        AnchorPoint::BottomLeft | AnchorPoint::BottomCenter | AnchorPoint::BottomRight => {
            bounds.y + bounds.height
        }
        _ => bounds.y,
    }
}

pub fn get_reference_point(bounds: RectMm, anchor: AnchorPoint) -> (f64, f64) {
    (
        get_reference_x(bounds, anchor),
        get_reference_y(bounds, anchor),
    )
}

pub fn from_reference_point(
    x: f64,
    y: f64,
    width: f64,
    height: f64,
    anchor: AnchorPoint,
) -> RectMm {
    let rx = match anchor {
        AnchorPoint::TopCenter | AnchorPoint::MiddleCenter | AnchorPoint::BottomCenter => {
            x - width / 2.0
        }
        AnchorPoint::TopRight | AnchorPoint::MiddleRight | AnchorPoint::BottomRight => x - width,
        _ => x,
    };
    let ry = match anchor {
        AnchorPoint::MiddleLeft | AnchorPoint::MiddleCenter | AnchorPoint::MiddleRight => {
            y - height / 2.0
        }
        AnchorPoint::BottomLeft | AnchorPoint::BottomCenter | AnchorPoint::BottomRight => {
            y - height
        }
        _ => y,
    };
    RectMm::new(rx, ry, width, height)
}

pub fn resize_from_anchor(bounds: RectMm, anchor: AnchorPoint, width: f64, height: f64) -> RectMm {
    let (rx, ry) = get_reference_point(bounds, anchor);
    from_reference_point(rx, ry, width, height, anchor)
}

pub fn counter_settings_from(source: &LabelObjectDataSource) -> CounterSequenceSettings {
    CounterSequenceSettings {
        pad_length: source.pad_length,
        method: source.counter_method,
        lowercase: source.counter_lowercase,
        preserve_width: source.counter_preserve_width,
        every: source.counter_every,
        reset_after: source.counter_reset_after,
        underflow: source.counter_underflow,
    }
}

pub fn counter_sequence_index(settings: CounterSequenceSettings, label_index: i32) -> i32 {
    let every = if settings.every <= 0 {
        1
    } else {
        settings.every
    };
    let step_idx = label_index.max(0) / every;
    if settings.reset_after <= 0 {
        step_idx
    } else {
        step_idx % settings.reset_after
    }
}

fn counter_wrap(settings: CounterSequenceSettings, value: i64) -> i64 {
    let radix: i64 = match settings.method {
        CounterSequenceMethod::Alphabetic => 26,
        CounterSequenceMethod::Alphanumeric => 36,
        CounterSequenceMethod::Numeric => 10,
    };
    let digits = if settings.pad_length <= 0 {
        1
    } else {
        settings.pad_length
    };
    let mut modulus: i64 = 1;
    for _ in 0..digits {
        if modulus > i64::MAX / radix {
            return 0;
        }
        modulus *= radix;
    }
    let rem = value % modulus;
    if rem >= 0 { rem } else { rem + modulus }
}

pub fn counter_value_at(
    settings: CounterSequenceSettings,
    start: i64,
    step: i64,
    decrement: bool,
    index: i32,
) -> Result<i64, String> {
    let delta = if decrement {
        step.checked_neg()
            .ok_or("Arithmetic operation resulted in an overflow.")?
    } else {
        step
    };
    let prod = delta
        .checked_mul(index as i64)
        .ok_or("Arithmetic operation resulted in an overflow.")?;
    let val = start
        .checked_add(prod)
        .ok_or("Arithmetic operation resulted in an overflow.")?;
    if val >= 0 {
        return Ok(val);
    }
    Ok(match settings.underflow {
        CounterUnderflowBehavior::Negative => val,
        CounterUnderflowBehavior::Wrap => counter_wrap(settings, val),
        CounterUnderflowBehavior::Stop => 0,
    })
}

fn counter_alphabet(method: CounterSequenceMethod, lowercase: bool) -> &'static [u8] {
    match (method, lowercase) {
        (CounterSequenceMethod::Alphabetic, false) => b"ABCDEFGHIJKLMNOPQRSTUVWXYZ",
        (CounterSequenceMethod::Alphabetic, true) => b"abcdefghijklmnopqrstuvwxyz",
        (CounterSequenceMethod::Alphanumeric, false) => b"0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ",
        (CounterSequenceMethod::Alphanumeric, true) => b"0123456789abcdefghijklmnopqrstuvwxyz",
        (CounterSequenceMethod::Numeric, _) => b"0123456789",
    }
}

pub fn format_counter(settings: CounterSequenceSettings, number: i64) -> String {
    let negative = number < 0;
    let mut mag: u128 = number.unsigned_abs() as u128;
    let alphabet = counter_alphabet(settings.method, settings.lowercase);
    let radix = alphabet.len() as u128;

    if settings.preserve_width
        && settings.pad_length > 0
        && let Some(modulus) = radix.checked_pow(settings.pad_length as u32)
    {
        mag %= modulus;
    }

    let mut digits = Vec::new();
    loop {
        digits.push(alphabet[(mag % radix) as usize] as char);
        mag /= radix;
        if mag == 0 {
            break;
        }
    }
    digits.reverse();

    let pad_width = settings.pad_length.max(0) as usize;
    let pad_char = alphabet[0] as char;
    let mut out = String::new();
    if negative {
        out.push('-');
    }
    if digits.len() < pad_width {
        for _ in 0..(pad_width - digits.len()) {
            out.push(pad_char);
        }
    }
    for ch in digits {
        out.push(ch);
    }
    out
}

pub fn counter_print_input_key(source: &LabelObjectDataSource) -> String {
    format!("__printcore_counter_start_{}", source.id)
}

pub const PARAMETER_PREFIX: char = '@';

pub fn is_parameter_binding(binding: Option<&str>) -> bool {
    match binding {
        Some(b) => b.starts_with(PARAMETER_PREFIX) && b.len() > 1,
        None => false,
    }
}

pub fn get_parameter_name(binding: Option<&str>) -> Option<String> {
    if is_parameter_binding(binding) {
        binding.map(|b| b[1..].to_string())
    } else {
        None
    }
}

pub fn to_binding(parameter_name: &str) -> String {
    format!("@{}", parameter_name.trim())
}

pub fn get_binding_lookup_key(binding: Option<&str>) -> Option<String> {
    if is_parameter_binding(binding) {
        binding.map(|b| b[1..].to_string())
    } else {
        binding.map(ToString::to_string)
    }
}

pub fn get_ordered_data_sources(obj: &LabelObjectBase) -> Vec<&LabelObjectDataSource> {
    let mut items: Vec<&LabelObjectDataSource> = obj.data_sources.iter().collect();
    items.sort_by(|a, b| a.index.cmp(&b.index).then_with(|| a.id.cmp(&b.id)));
    items
}

pub fn get_source_lookup_key(source: &LabelObjectDataSource) -> Option<String> {
    match source.kind {
        LabelObjectDataSourceKind::Parameter => source
            .parameter_name
            .as_deref()
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(ToString::to_string),
        LabelObjectDataSourceKind::Database => source
            .field_name
            .as_deref()
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(ToString::to_string),
        _ => None,
    }
}

pub fn to_legacy_binding(source: &LabelObjectDataSource) -> Option<String> {
    match source.kind {
        LabelObjectDataSourceKind::Parameter => source
            .parameter_name
            .as_deref()
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(to_binding),
        LabelObjectDataSourceKind::Database => source
            .field_name
            .as_deref()
            .map(str::trim)
            .filter(|s| !s.is_empty())
            .map(ToString::to_string),
        _ => None,
    }
}

pub fn design_placeholder(
    source: &LabelObjectDataSource,
    kind_override: Option<LabelObjectDataSourceKind>,
) -> String {
    let kind = kind_override.unwrap_or(source.kind);
    if kind == LabelObjectDataSourceKind::Input {
        return source.value.clone().unwrap_or_default();
    }
    let label = match kind {
        LabelObjectDataSourceKind::Parameter => source.parameter_name.as_deref(),
        LabelObjectDataSourceKind::Database => source.field_name.as_deref(),
        LabelObjectDataSourceKind::Reference => source
            .name
            .as_deref()
            .or(source.reference_object_id.as_deref()),
        LabelObjectDataSourceKind::Input => None,
    };
    let name = match label.map(str::trim).filter(|s| !s.is_empty()) {
        Some(s) => s.to_string(),
        None => source.display_name(),
    };
    format!("#{name}")
}

fn replace_case_insensitive(text: &str, needle: &str, replacement: &str) -> String {
    if needle.is_empty() {
        return text.to_string();
    }
    let lower_text: Vec<char> = text.to_lowercase().chars().collect();
    let lower_needle: Vec<char> = needle.to_lowercase().chars().collect();
    let orig_chars: Vec<char> = text.chars().collect();
    if lower_text.len() != orig_chars.len() || lower_needle.is_empty() {
        return text.replace(needle, replacement);
    }
    let mut out = String::with_capacity(text.len());
    let mut i = 0;
    while i < orig_chars.len() {
        if i + lower_needle.len() <= lower_text.len()
            && lower_text[i..i + lower_needle.len()] == lower_needle[..]
        {
            out.push_str(replacement);
            i += lower_needle.len();
        } else {
            out.push(orig_chars[i]);
            i += 1;
        }
    }
    out
}

fn is_iso646_invariant(ch: char) -> bool {
    if (ch as u32) > 127 {
        return false;
    }
    ch.is_ascii_alphanumeric() || ch == ' ' || "!\"%&'()*+,-./:;<=>?_".contains(ch)
}

fn is_currency_extra(source: &LabelObjectDataSource, ch: char) -> bool {
    matches!(ch as u32, 32 | 39 | 40 | 41 | 43 | 44 | 45 | 46 | 160)
        || source.decimal_separator.contains(ch)
        || source.group_separator.contains(ch)
        || source.currency_symbol.contains(ch)
}

fn is_currency_symbol(ch: char) -> bool {
    matches!(
        ch,
        '$' | '¢'
            | '£'
            | '¤'
            | '¥'
            | '€'
            | '₹'
            | '₩'
            | '₫'
            | '₽'
            | '₺'
            | '฿'
            | '₴'
            | '₦'
            | '₱'
    )
}

fn passes_char_filter(source: &LabelObjectDataSource, ch: char, custom: &HashSet<char>) -> bool {
    match source.character_filter_mode {
        CharacterFilterMode::NumericOnly => ch.is_numeric(),
        CharacterFilterMode::CurrencyOnly => {
            ch.is_numeric() || is_currency_symbol(ch) || is_currency_extra(source, ch)
        }
        CharacterFilterMode::HexadecimalOnly => ch.is_ascii_hexdigit(),
        CharacterFilterMode::AlphaOnly => ch.is_alphabetic(),
        CharacterFilterMode::AlphanumericOnly => ch.is_alphanumeric(),
        CharacterFilterMode::Iso646InvariantOnly => is_iso646_invariant(ch),
        CharacterFilterMode::Custom => custom.contains(&ch),
        CharacterFilterMode::All => true,
    }
}

pub fn apply_transforms(
    source: &LabelObjectDataSource,
    value: Option<&str>,
    placeholder: bool,
) -> String {
    let mut text = value.unwrap_or_default().to_string();
    if !placeholder {
        if !source.search_text.is_empty() {
            text = if source.search_match_case {
                text.replace(&source.search_text, &source.replacement_text)
            } else {
                replace_case_insensitive(&text, &source.search_text, &source.replacement_text)
            };
        }
        if source.character_filter_mode != CharacterFilterMode::All {
            let custom: HashSet<char> = source.character_filter_characters.chars().collect();
            text = text
                .chars()
                .filter(|&c| passes_char_filter(source, c, &custom))
                .collect();
        }
        text = match source.character_case_conversion {
            CharacterCaseConversion::Uppercase => text.to_uppercase(),
            CharacterCaseConversion::Lowercase => text.to_lowercase(),
            CharacterCaseConversion::None => text,
        };
    }
    format!("{}{text}{}", source.prefix, source.suffix)
}
