//! `oddclipboard` in the terminals of Windows. The app is a program with windows, and Windows lets no such program write
//! into the terminal that started it. This small one can. It passes on what was typed and shows the answer.
//!
//! The open app does the work, so its window always shows the same. While it is closed, `OddClipboard.exe --serve` does
//! it: no window opens, and it ends after one command. How they talk is written down in `CommandIo.cs`.

#![cfg_attr(windows, warn(clippy::pedantic))]

#[cfg(windows)]
mod talk;
#[cfg(windows)]
mod win;

#[cfg(windows)]
fn main() {
    win::end_with_130_after_ctrl_c();
    let code = run().unwrap_or_else(|problem| {
        eprintln!("oddclipboard: {problem}");
        1
    });
    std::process::exit(code);
}

#[cfg(not(windows))]
fn main() {
    eprintln!("On Mac and Linux the app itself is the command.");
    std::process::exit(1);
}

#[cfg(windows)]
fn run() -> Result<i32, String> {
    use std::path::PathBuf;

    let words: Vec<String> = std::env::args_os().skip(1).map(|word| word.to_string_lossy().into_owned()).collect();
    let here = std::env::current_exe().map_err(|e| e.to_string())?;
    // current\command\oddclipboard.exe, beside current\OddClipboard.exe
    let app = here.parent().and_then(|folder| folder.parent()).map(|folder| folder.join("OddClipboard.exe")).unwrap_or_default();
    let app = std::env::var_os("ODDCLIPBOARD_APP").map_or(app, PathBuf::from);

    let data = talk::data_folder(&app);
    // Who holds the lock is the app that is just starting, and answers soon, or another command that is done soon.
    let lock = std::path::Path::new(&data).join("running.lock");
    let pipe = if let Some(pipe) = win::Pipe::open(&talk::pipe_name(&data), || win::is_locked(&lock))? {
        pipe
    } else {
        let name = talk::own_pipe_name();
        let mut serving = win::start(&app, &name).map_err(|e| format!("{} couldn't start: {e}", app.display()))?;
        win::Pipe::open(&name, || matches!(serving.try_wait(), Ok(None)))?.ok_or("OddClipboard doesn't answer. Its log may say why.")?
    };
    talk::talk(pipe, &words).map_err(|e| match e.kind() {
        std::io::ErrorKind::Other => e.to_string(),
        _ => format!("OddClipboard stopped answering: {e}"),
    })
}
