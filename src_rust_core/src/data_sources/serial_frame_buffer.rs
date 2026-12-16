use super::models::SerialFraming;

#[derive(Debug, Default, Clone)]
pub struct SerialFrameBuffer {
    buffer: Vec<u8>,
    started: bool,
    last_append_ms: i64,
}

impl SerialFrameBuffer {
    pub fn new() -> Self {
        Self::default()
    }

    pub fn count(&self) -> usize {
        self.buffer.len()
    }

    pub fn clear(&mut self) {
        self.buffer.clear();
        self.started = false;
    }

    pub fn validate(framing: &SerialFraming) -> Result<(), String> {
        if framing.max_frame_bytes <= 0 {
            return Err("Serial frame limit must be positive.".to_string());
        }
        if !matches!(
            framing.mode.as_str(),
            "terminator" | "length" | "silence" | "startEnd"
        ) {
            return Err("Unknown serial framing mode.".to_string());
        }
        if matches!(framing.mode.as_str(), "terminator" | "startEnd")
            && framing
                .terminator_bytes
                .as_ref()
                .is_none_or(|b| b.is_empty())
        {
            return Err("Serial terminator is required.".to_string());
        }
        if framing.mode == "startEnd" && framing.start_bytes.as_ref().is_none_or(|b| b.is_empty()) {
            return Err("Serial start marker is required.".to_string());
        }
        if framing.mode == "length"
            && (framing.fixed_length <= 0 || framing.fixed_length > framing.max_frame_bytes)
        {
            return Err(
                "Serial frame length must be positive and within the frame limit.".to_string(),
            );
        }
        if framing.mode == "silence" && framing.silence_ms <= 0 {
            return Err("Serial silence interval must be positive.".to_string());
        }
        Ok(())
    }

    pub fn append(&mut self, bytes: &[u8], now_ms: i64) {
        self.buffer.extend_from_slice(bytes);
        if !bytes.is_empty() {
            self.last_append_ms = now_ms;
        }
    }

    pub fn try_read(
        &mut self,
        framing: &SerialFraming,
        now_ms: i64,
    ) -> Result<Option<Vec<u8>>, String> {
        Self::validate(framing)?;
        if framing.mode == "startEnd" && !self.started {
            let start = framing.start_bytes.as_deref().unwrap_or(&[]);
            match find_subslice(&self.buffer, start) {
                None => {
                    let drop_count = self
                        .buffer
                        .len()
                        .saturating_sub(start.len().saturating_sub(1));
                    self.buffer.drain(0..drop_count);
                    return Ok(None);
                }
                Some(idx) => {
                    self.buffer.drain(0..idx + start.len());
                    self.started = true;
                }
            }
        }

        let mut frame_len: Option<usize> = None;
        let mut delimiter_len: usize = 0;

        if matches!(framing.mode.as_str(), "terminator" | "startEnd") {
            let term = framing.terminator_bytes.as_deref().unwrap_or(&[]);
            frame_len = find_subslice(&self.buffer, term);
            delimiter_len = term.len();
        } else if framing.mode == "length" && self.buffer.len() >= framing.fixed_length as usize {
            frame_len = Some(framing.fixed_length as usize);
        } else if framing.mode == "silence"
            && !self.buffer.is_empty()
            && now_ms - self.last_append_ms >= framing.silence_ms as i64
        {
            frame_len = Some(self.buffer.len());
        }

        let max_bytes = framing.max_frame_bytes as usize;
        let overflow = match frame_len {
            Some(len) => len > max_bytes,
            None => self.buffer.len() > max_bytes + delimiter_len.saturating_sub(1),
        };
        if overflow {
            self.clear();
            return Err("Serial frame exceeds the configured byte limit.".to_string());
        }

        let Some(len) = frame_len else {
            return Ok(None);
        };

        let frame = self.buffer[..len].to_vec();
        self.buffer.drain(0..len + delimiter_len);
        self.started = false;
        Ok(Some(frame))
    }
}

fn find_subslice(haystack: &[u8], needle: &[u8]) -> Option<usize> {
    if needle.is_empty() {
        return Some(0);
    }
    haystack.windows(needle.len()).position(|w| w == needle)
}
