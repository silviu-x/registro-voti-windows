use chrono::NaiveDate;
use regex::Regex;
use serde::Serialize;
use std::ffi::{c_char, CStr, CString};
use std::sync::LazyLock;

static DATE: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"\b(\d{1,2})[./-](\d{1,2})[./-](\d{4}|\d{2})\b").unwrap());
static SCORE: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"^([0-9]{1,2})(?:[.,]([0-9]{1,2})|/([0-9]{1,2})|([+½-]))?$").unwrap());
static TIME: LazyLock<Regex> = LazyLock::new(|| Regex::new(r"\b\d{1,2}:\d{2}\b").unwrap());

fn grade(raw: &str) -> Option<f64> {
    let clean = raw.split_whitespace().collect::<String>().replace(['−','–'], "-");
    let m = SCORE.captures(&clean)?;
    let base: f64 = m[1].parse().ok()?;
    let value = if let Some(decimal) = m.get(2) {
        format!("{}.{}", &m[1], decimal.as_str()).parse().ok()?
    } else if let Some(pair) = m.get(3) {
        let next: f64 = pair.as_str().parse().ok()?;
        if (base-next).abs() != 1.0 { return None; }
        (base + next) / 2.0
    } else {
        base + match m.get(4).map(|v| v.as_str()) { Some("+") => 0.25, Some("-") => -0.25, Some("½") => 0.5, _ => 0.0 }
    };
    (2.0..=10.0).contains(&value).then_some(value)
}

#[derive(Serialize)]
struct Draft { subject: String, label: String, date: String, kind: String }
fn recognize(text: &str) -> Vec<Draft> {
    let mut rows = Vec::new();
    let mut heading = String::new();
    for line in text.lines() {
        let date = DATE.captures(line).and_then(|m| {
            let mut year: i32 = m[3].parse().ok()?;
            if m[3].len()==2 { year += 2000; }
            NaiveDate::from_ymd_opt(year,m[2].parse().ok()?,m[1].parse().ok()?)
        });
        let without_dates = DATE.replace_all(line, " ");
        let clean = TIME.replace_all(&without_dates, " ");
        let mut names = Vec::new();
        let mut scores = Vec::new();
        let mut kind = "Scritto";
        for token in clean.split(|c: char| c.is_whitespace() || c=='|' || c==';').filter(|s| !s.is_empty()) {
            if let Some(t) = ["Orale","Scritto","Pratico","Laboratorio"].iter().find(|t|t.eq_ignore_ascii_case(token)) {kind=t;}
            else if grade(token).is_some() {scores.push(token);}
            else if token.chars().any(char::is_alphabetic) {names.push(token);}
        }
        if !names.is_empty() {heading=names.join(" ");}
        for score in scores {
            rows.push(Draft{subject:heading.clone(), label:score.into(), date:date.map(|d|d.to_string()).unwrap_or_default(), kind:kind.into()});
        }
    }
    rows
}

// Input strings are borrowed UTF-8 buffers supplied by the desktop client.
#[no_mangle]
pub unsafe extern "C" fn rv_grade(raw: *const c_char) -> f64 {
    if raw.is_null() {return f64::NAN;}
    CStr::from_ptr(raw).to_str().ok().and_then(grade).unwrap_or(f64::NAN)
}

#[no_mangle]
pub unsafe extern "C" fn rv_rows(raw: *const c_char) -> *mut c_char {
    if raw.is_null() {return std::ptr::null_mut();}
    let rows=recognize(&CStr::from_ptr(raw).to_string_lossy());
    CString::new(serde_json::to_string(&rows).unwrap()).unwrap().into_raw()
}

#[no_mangle]
pub unsafe extern "C" fn rv_free(raw: *mut c_char) {
    if !raw.is_null() {drop(CString::from_raw(raw));}
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn web_grades(){
        for (s,n) in [("6+",6.25),("7−",6.75),("6½",6.5),("7/6",6.5),("6,75",6.75)] {assert_eq!(grade(s),Some(n));}
        for s in ["1","10+","7/9","6.5+","6e0"] {assert_eq!(grade(s),None);}
    }
    #[test] fn mixed_dates(){
        let rows=recognize("Matematica 7 Orale 04/11/26 10:30\nStoria 6+ 31/02/2026\nItaliano 8");
        assert_eq!(rows.len(),3);
        assert_eq!((&rows[0].date,&rows[0].kind),(&"2026-11-04".into(),&"Orale".into()));
        assert!(rows[1].date.is_empty() && rows[2].date.is_empty());
    }
}


// The client supplies one sum and count per subject, in the same order.
#[no_mangle]
pub unsafe extern "C" fn rv_average(sums: *const f64, counts: *const u32, length: usize, by_subject: bool) -> f64 {
    if sums.is_null() || counts.is_null() || length == 0 { return f64::NAN; }
    let sums = std::slice::from_raw_parts(sums, length);
    let counts = std::slice::from_raw_parts(counts, length);
    if counts.contains(&0) { return f64::NAN; }
    if by_subject {
        sums.iter().zip(counts).map(|(s,n)|s/f64::from(*n)).sum::<f64>() / length as f64
    } else {
        sums.iter().sum::<f64>() / counts.iter().map(|n|f64::from(*n)).sum::<f64>()
    }
}
