//! px-snip 原生捕获及图像计算。接口只接收调用方持有的连续 BGRA8 缓冲区。
use std::{ffi::c_void, ptr::null_mut, slice};
type Handle = *mut c_void;
#[link(name = "user32")]
extern "system" {
    // 输入窗口或空指针代表桌面，返回需释放的设备上下文。
    fn GetDC(window: Handle) -> Handle;
    // 输入窗口和上下文，释放占用并返回成功标志。
    fn ReleaseDC(window: Handle, dc: Handle) -> i32;
}
#[link(name = "gdi32")]
extern "system" {
    // 以源设备为模板分配兼容绘图上下文，失败返回空。
    fn CreateCompatibleDC(dc: Handle) -> Handle;
    // 根据位图描述分配 DIB 并写出其地址，返回需删除的位图。
    fn CreateDIBSection(
        dc: Handle,
        info: *const i32,
        usage: u32,
        bits: *mut *mut u8,
        file: Handle,
        off: u32,
    ) -> Handle;
    // 选择设备对象并返回原对象，以便释放前恢复。
    fn SelectObject(dc: Handle, obj: Handle) -> Handle;
    // 从指定屏幕原点复制指定尺寸的实际像素，返回成功标志。
    fn BitBlt(
        dst: Handle,
        x: i32,
        y: i32,
        w: i32,
        h: i32,
        src: Handle,
        left: i32,
        top: i32,
        mode: u32,
    ) -> i32;
    // 提交排队中的绘制，返回成功标志。
    fn GdiFlush() -> i32;
    // 分别释放位图和兼容上下文，返回非零表示成功。
    fn DeleteObject(obj: Handle) -> i32;
    fn DeleteDC(dc: Handle) -> i32;
}

/// 以物理坐标与尺寸计算所需缓冲区长度，拒绝空图及过大的内存申请。无副作用。
fn size(w: i32, h: i32) -> Option<usize> {
    (w > 0 && h > 0 && (w as i64) * (h as i64) <= 100_000_000).then(|| w as usize * h as usize * 4)
}

/// 从有符号坐标 (x,y) 抓取 w×h 桌面，写入长度 len 的 out。返回 1 表示成功。
/// Safety: out 必须独占且可写。函数不会在返回后继续使用该内存。
#[no_mangle]
pub unsafe extern "C" fn px_freeze(
    x: i32,
    y: i32,
    w: i32,
    h: i32,
    out: *mut u8,
    len: usize,
) -> i32 {
    if size(w, h) != Some(len) || out.is_null() {
        return 0;
    }
    let screen = GetDC(null_mut());
    if screen.is_null() {
        return 0;
    }
    let dst = CreateCompatibleDC(screen);
    let mut ok = false;
    if !dst.is_null() {
        // 负高度为从上到下的 DIB。CAPTUREBLT 包含分层窗口，覆盖层在调用前隐藏。
        let info = [40, w, -h, 0x00200001, 0, 0, 0, 0, 0, 0, 0];
        let mut bits = null_mut();
        let bmp = CreateDIBSection(screen, info.as_ptr(), 0, &mut bits, null_mut(), 0);
        if !bmp.is_null() {
            let old = SelectObject(dst, bmp);
            if !old.is_null() && !bits.is_null() {
                ok = BitBlt(dst, 0, 0, w, h, screen, x, y, 0x40cc0020) != 0 && GdiFlush() != 0;
                if ok {
                    std::ptr::copy_nonoverlapping(bits, out, len);
                    for a in slice::from_raw_parts_mut(out, len)
                        .iter_mut()
                        .skip(3)
                        .step_by(4)
                    {
                        *a = 255;
                    }
                }
                SelectObject(dst, old);
            }
            DeleteObject(bmp);
        }
        DeleteDC(dst);
    }
    ReleaseDC(null_mut(), screen);
    i32::from(ok)
}

/// 比较两帧的抽样行，返回平均绝对误差。输入为两帧、宽度、垂直偏移和采样行数，不改动帧。
fn err(a: &[u8], b: &[u8], w: usize, shift: usize, rows: usize, count: usize) -> f64 {
    let (mut sum, mut n) = (0usize, 0);
    for j in 0..count {
        let i1 = (j * rows / count + shift) * w;
        let i2 = j * rows / count * w;
        for x in (0..w).step_by((w / 32).max(1)) {
            for c in 0..3 {
                sum += a[(i1 + x) * 4 + c].abs_diff(b[(i2 + x) * 4 + c]) as usize;
                n += 1;
            }
        }
    }
    sum as f64 / n as f64
}

/// 比较两张 w×h 连续图，返回新增高度。0 表示重复，-1 表示需要手动指定重叠。无副作用。
/// Safety: 两个指针各指向 w×h×4 字节的只读图。
#[no_mangle]
pub unsafe extern "C" fn px_shift(a: *const u8, b: *const u8, w: i32, h: i32) -> i32 {
    let Some(n) = size(w, h) else { return -1 };
    if h < 20 || a.is_null() || b.is_null() {
        return -1;
    }
    let (w, h) = (w as usize, h as usize);
    let (a, b) = (slice::from_raw_parts(a, n), slice::from_raw_parts(b, n));
    if a == b || err(a, b, w, 0, h, 128) < 0.12 {
        return 0;
    }
    let mut candidates: Vec<_> = (1..=h - h.max(120) / 10)
        .map(|d| (err(a, b, w, d, h - d, 18), d))
        .collect();
    candidates.sort_unstable_by(|a, b| a.0.total_cmp(&b.0));
    let mut best = (4.5, -1);
    for &(_, d) in candidates.iter().take(12) {
        let e = err(a, b, w, d, h - d, 160);
        if e < best.0 {
            best = (e, d as i32);
        }
    }
    best.1
}

/// 处理 w×h 的冻结图，kind 选择模式，cx、cy 为焦点，v 为强度。只改写 dst 并返回是否成功。
/// Safety: src 和 dst 均含 w×h×4 字节且互不重叠，dst 必须可写。
#[no_mangle]
pub unsafe extern "C" fn px_fx(
    src: *const u8,
    dst: *mut u8,
    w: i32,
    h: i32,
    kind: i32,
    cx: i32,
    cy: i32,
    v: i32,
) -> i32 {
    let Some(n) = size(w, h) else { return 0 };
    if src.is_null() || dst.is_null() {
        return 0;
    }
    let (s, d) = (
        slice::from_raw_parts(src, n),
        slice::from_raw_parts_mut(dst, n),
    );
    let (cx, cy) = (cx.clamp(0, w - 1), cy.clamp(0, h - 1));
    // 采样时限制边缘，防止镜像坐标越界。
    let at = |x: i32, y: i32| ((y.clamp(0, h - 1) * w + x.clamp(0, w - 1)) * 4) as usize;
    let origin = at(cx, cy);
    let v = v.clamp(1, 100);
    let f = v as f32 / 100.;
    let r = w.min(h) as f32 * 0.6;
    for y in 0..h {
        for x in 0..w {
            let i = at(x, y);
            let (dx, dy) = ((x - cx) as f32, (y - cy) as f32);
            let dist = (dx * dx + dy * dy).sqrt();
            let t = (1. - dist / r).max(0.);
            let (u, z) = match kind {
                1 => {
                    let k = 2 + v / 3;
                    (x / k * k, y / k * k)
                }
                2 | 3 | 4 => {
                    let angle = if kind == 4 {
                        let a = dy.atan2(dx);
                        (a * 4.).cos().acos() / 4.
                    } else {
                        dy.atan2(dx) + t * t * f * if kind == 2 { 12. } else { 3. }
                    };
                    let radius = dist * if kind == 2 { 1. + f * t * 3. } else { 1. };
                    (
                        cx + (radius * angle.cos()) as i32,
                        cy + (radius * angle.sin()) as i32,
                    )
                }
                5 => (cx - (x - cx).abs(), cy - (y - cy).abs()),
                6 => {
                    let a = 2 + v / 25;
                    ((x * a) % w, (y * a) % h)
                }
                7 => {
                    let a = ((x / 29 + y / 31) * 7349 % 33 - 16) * v / 25;
                    (x + a, y - a)
                }
                8 => {
                    let scale = 1. + (dist / 10.).sin() * 0.1 * t * f;
                    (cx + (dx * scale) as i32, cy + (dy * scale) as i32)
                }
                _ => (x, y),
            };
            let j = at(u, z);
            let gray =
                (s[j] as u32 * 11 + s[j + 1] as u32 * 59 + s[j + 2] as u32 * 30) as f32 / 100.;
            let gap = (0..3)
                .map(|c| s[j + c].abs_diff(s[origin + c]) as i32)
                .sum::<i32>();
            for c in 0..3 {
                let p = s[j + c] as f32;
                d[i + c] = match kind {
                    9 if gap > v * 3 => gray,
                    10 => p * (0.16 + (t * 2.).min(1.) * 0.84),
                    11 => gray,
                    12 => 255. - p,
                    13 => p + (v - 50) as f32 * 3.,
                    14 => (p - 128.) * f * 2. + 128.,
                    15 => gray + (p - gray) * f * 2.,
                    16 | 17 => {
                        let mean = (s[at(x - 1, y) + c] as f32
                            + s[at(x + 1, y) + c] as f32
                            + s[at(x, y - 1) + c] as f32
                            + s[at(x, y + 1) + c] as f32)
                            * 0.25;
                        if kind == 16 {
                            p + (p - mean) * f * 4.
                        } else {
                            p + (mean - p) * f
                        }
                    }
                    18 => p * (1. - f * y as f32 / h as f32),
                    _ => p,
                }
                .clamp(0., 255.) as u8;
            }
            d[i + 3] = s[j + 3];
        }
    }
    1
}
/// 编码连续 BGRA 数据为无损 JXL，返回长度并写出只读字节指针。失败返回零。
/// Safety: src 需包含完整帧，output 需可写；成功后的地址由 px_release 释放。
#[no_mangle]
pub unsafe extern "C" fn px_jxl(src: *const u8, w: i32, h: i32, output: *mut *mut u8) -> usize {
    use zune_core::{bit_depth::BitDepth, colorspace::ColorSpace, options::EncoderOptions};
    let Some(n) = size(w, h) else { return 0 };
    if src.is_null() || output.is_null() {
        return 0;
    }
    let mut rgba = slice::from_raw_parts(src, n).to_vec();
    let opaque = rgba.chunks_exact(4).all(|p| p[3] == 255);
    for p in rgba.chunks_exact_mut(4) {
        p.swap(0, 2);
    }
    if opaque {
        for i in 0..n / 4 {
            rgba.copy_within(4 * i..4 * i + 3, 3 * i);
        }
        rgba.truncate(n / 4 * 3);
    }
    // 隔离编解码器异常，避免影响正在编辑的工程。
    std::panic::catch_unwind(|| {
        let opts = EncoderOptions::new(
            w as usize,
            h as usize,
            if opaque {
                ColorSpace::RGB
            } else {
                ColorSpace::RGBA
            },
            BitDepth::Eight,
        );
        let mut data = Vec::new();
        if zune_jpegxl::JxlSimpleEncoder::new(&rgba, opts)
            .encode(&mut data)
            .is_err()
            || data.is_empty()
        {
            return 0;
        }
        let result = data.into_boxed_slice();
        let len = result.len();
        *output = Box::into_raw(result) as *mut u8;
        len
    })
    .unwrap_or(0)
}

/// 释放一次由 px_jxl 返回的指针和长度，不返回值。
/// Safety: 指针必须仍有效，长度须与编码器返回值完全一致。
#[no_mangle]
pub unsafe extern "C" fn px_release(data: *mut u8, n: usize) {
    if !data.is_null() {
        drop(Box::from_raw(std::ptr::slice_from_raw_parts_mut(data, n)));
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    /// 构造偏移帧验证拼接与停滚，不读桌面也不写文件。
    #[test]
    fn overlap() {
        let a: Vec<_> = (0..48000)
            .map(|i| ((i * i as i64 / 311) % 251) as u8)
            .collect();
        unsafe {
            assert_eq!(px_shift(a.as_ptr(), a.as_ptr().add(7200), 100, 100), 18);
            assert_eq!(px_shift(a.as_ptr(), a.as_ptr(), 100, 100), 0);
        }
    }
    /// 验证越界输入被拒绝，小图处理保持透明度。无外部副作用。
    #[test]
    fn bounds() {
        assert!(size(-1, 10).is_none());
        let a = [0, 1, 2, 3];
        let mut b = [0; 4];
        unsafe {
            px_fx(a.as_ptr(), b.as_mut_ptr(), 1, 1, 12, -100, 5, 50);
        }
        assert_eq!(b, [255, 254, 253, 3]);
    }
}
