use std::panic::{catch_unwind, AssertUnwindSafe};
use std::slice;

#[no_mangle]
pub unsafe extern "C" fn smz_oxipng_optimize(
    input: *const u8,
    input_len: usize,
    level: u8,
    out: *mut *mut u8,
    out_len: *mut usize,
) -> i32 {
    if input.is_null() || out.is_null() || out_len.is_null() {
        return -1;
    }
    let data = slice::from_raw_parts(input, input_len);
    let result = catch_unwind(AssertUnwindSafe(|| {
        let mut options = oxipng::Options::from_preset(level.min(6));
        options.strip = oxipng::StripChunks::None;
        oxipng::optimize_from_memory(data, &options)
    }));
    let optimised = match result {
        Ok(Ok(bytes)) if bytes.len() < data.len() => bytes,
        Ok(Ok(_)) => data.to_vec(),
        Ok(Err(_)) => return -2,
        Err(_) => return -3,
    };
    let mut boxed = optimised.into_boxed_slice();
    *out_len = boxed.len();
    *out = boxed.as_mut_ptr();
    std::mem::forget(boxed);
    0
}

#[no_mangle]
pub unsafe extern "C" fn smz_oxipng_free(ptr: *mut u8, len: usize) {
    if !ptr.is_null() {
        drop(Box::from_raw(slice::from_raw_parts_mut(ptr, len)));
    }
}
