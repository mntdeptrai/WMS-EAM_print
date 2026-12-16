pub const ASCII: &str = "ascii";
pub const HEX: &str = "hex";
pub const DEC: &str = "dec";

fn utf16_display(u: u16) -> char {
    char::from_u32(u as u32).unwrap_or('\u{FFFD}')
}

fn is_hex_digit(u: u16) -> bool {
    matches!(u, 0x30..=0x39 | 0x41..=0x46 | 0x61..=0x66)
}

fn hex_val(u: u16) -> Option<u8> {
    match u {
        0x30..=0x39 => Some((u - 0x30) as u8),
        0x41..=0x46 => Some((u - 0x41 + 10) as u8),
        0x61..=0x66 => Some((u - 0x61 + 10) as u8),
        _ => None,
    }
}

pub fn canonical(format: Option<&str>) -> &'static str {
    match format {
        Some(f) if f.eq_ignore_ascii_case(HEX) => HEX,
        Some(f) if f.eq_ignore_ascii_case(DEC) => DEC,
        _ => ASCII,
    }
}

pub fn parse(text: &str, format: Option<&str>) -> Result<Vec<u8>, String> {
    match canonical(format) {
        HEX => parse_hex(text),
        DEC => parse_dec(text),
        _ => parse_ascii(text),
    }
}

pub fn format(data: &[u8], format: Option<&str>) -> String {
    if data.is_empty() {
        return String::new();
    }
    match canonical(format) {
        HEX => format_hex(data),
        DEC => format_dec(data),
        _ => format_ascii(data),
    }
}

pub fn parse_ascii(text: &str) -> Result<Vec<u8>, String> {
    let units: Vec<u16> = text.encode_utf16().collect();
    let mut out = Vec::with_capacity(units.len());
    let mut i = 0;
    while i < units.len() {
        let c = units[i];
        if c != b'\\' as u16 {
            if c > 0xFF {
                return Err(format!(
                    "Character '{}' at position {i} is not a single-byte ASCII character.",
                    utf16_display(c)
                ));
            }
            out.push(c as u8);
            i += 1;
            continue;
        }
        if i + 1 >= units.len() {
            return Err("Dangling '\\' at end of ASCII payload.".to_string());
        }
        i += 1;
        let c2 = units[i];
        match c2 {
            0x72 => out.push(13),
            0x6E => out.push(10),
            0x74 => out.push(9),
            0x30 => out.push(0),
            0x5C => out.push(92),
            0x78 => {
                if i + 2 >= units.len() {
                    return Err(format!(
                        "Invalid \\x escape at position {}; expected two hex digits (e.g. \\x02).",
                        i - 1
                    ));
                }
                let (Some(hi), Some(lo)) = (hex_val(units[i + 1]), hex_val(units[i + 2])) else {
                    return Err(format!(
                        "Invalid \\x escape at position {}; expected two hex digits (e.g. \\x02).",
                        i - 1
                    ));
                };
                out.push((hi << 4) | lo);
                i += 2;
            }
            _ => {
                return Err(format!(
                    "Unknown escape sequence '\\{}' at position {}. Supported: \\r \\n \\t \\0 \\\\ \\xNN.",
                    utf16_display(c2),
                    i - 1
                ));
            }
        }
        i += 1;
    }
    Ok(out)
}

pub fn format_ascii(data: &[u8]) -> String {
    let mut out = String::with_capacity(data.len());
    for &b in data {
        match b {
            13 => out.push_str("\\r"),
            10 => out.push_str("\\n"),
            9 => out.push_str("\\t"),
            0 => out.push_str("\\0"),
            92 => out.push_str("\\\\"),
            32..=126 => out.push(b as char),
            _ => out.push_str(&format!("\\x{b:02X}")),
        }
    }
    out
}

pub fn parse_hex(text: &str) -> Result<Vec<u8>, String> {
    let units: Vec<u16> = text.encode_utf16().collect();
    let mut digits: Vec<u16> = Vec::with_capacity(units.len());
    for (i, &c) in units.iter().enumerate() {
        if matches!(c, 0x09 | 0x20 | 0x2C | 0x2D | 0x3B) {
            continue;
        }
        if (c == b'X' as u16 || c == b'x' as u16) && digits.last() == Some(&(b'0' as u16)) {
            digits.pop();
            continue;
        }
        if is_hex_digit(c) {
            digits.push(c);
            continue;
        }
        return Err(format!(
            "Invalid hex character '{}' at position {i}.",
            utf16_display(c)
        ));
    }
    if !digits.len().is_multiple_of(2) {
        return Err("Hex payload must contain an even number of hex digits.".to_string());
    }
    let mut out = Vec::with_capacity(digits.len() / 2);
    for pair in digits.as_chunks::<2>().0 {
        let hi = hex_val(pair[0]).unwrap_or(0);
        let lo = hex_val(pair[1]).unwrap_or(0);
        out.push((hi << 4) | lo);
    }
    Ok(out)
}

pub fn format_hex(data: &[u8]) -> String {
    let mut out = String::with_capacity(data.len() * 3);
    for (i, &b) in data.iter().enumerate() {
        if i > 0 {
            out.push(' ');
        }
        out.push_str(&format!("{b:02X}"));
    }
    out
}

pub fn parse_dec(text: &str) -> Result<Vec<u8>, String> {
    let mut out = Vec::new();
    for part in text.split([' ', '\t', ',', ';']) {
        if part.is_empty() {
            continue;
        }
        let Ok(value) = part.trim().parse::<i32>() else {
            return Err(format!("'{part}' is not a decimal number."));
        };
        if !(0..=255).contains(&value) {
            return Err(format!(
                "Decimal byte value '{value}' is out of range 0–255."
            ));
        }
        out.push(value as u8);
    }
    Ok(out)
}

pub fn format_dec(data: &[u8]) -> String {
    let mut out = String::with_capacity(data.len() * 4);
    for (i, &b) in data.iter().enumerate() {
        if i > 0 {
            out.push(' ');
        }
        out.push_str(&b.to_string());
    }
    out
}
