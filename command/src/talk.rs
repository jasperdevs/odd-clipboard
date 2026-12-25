//! The words that go to the app, and what comes back. Each message is a letter, a length in four bytes, and the data.

use std::ffi::OsString;
use std::io::{self, BufRead, IsTerminal, Read, Write};
use std::path::{Path, PathBuf};
use std::time::{SystemTime, UNIX_EPOCH};

const LARGEST: usize = 16 * 1024 * 1024;
const PIECE: usize = 256 * 1024;

/// Where the app keeps its history, found the same way as in `AppPaths.cs`.
pub fn data_folder(app: &Path) -> String {
    find_data_folder(app, |name| std::env::var_os(name).filter(|value| !value.is_empty())).to_string_lossy().into_owned()
}

fn find_data_folder(app: &Path, variable: impl Fn(&str) -> Option<OsString>) -> PathBuf {
    if let Some(folder) = variable("ODDCLIPBOARD_DATA") {
        return folder.into();
    }
    // A portable copy has everything beside it.
    if let Some(root) = app.parent().and_then(Path::parent)
        && root.join(".portable").exists()
    {
        return root.join("OddClipboard Data");
    }
    PathBuf::from(variable("LOCALAPPDATA").unwrap_or_default()).join("OddClipboard")
}

/// The same name as `SingleInstance.PipeName` makes.
pub fn pipe_name(data: &str) -> String {
    let hash = data.bytes().fold(14_695_981_039_346_656_037_u64, |hash, byte| (hash ^ u64::from(byte.to_ascii_lowercase())).wrapping_mul(1_099_511_628_211));
    format!("OddClipboard-{hash:016x}")
}

/// For one command only.
pub fn own_pipe_name() -> String {
    let now = SystemTime::now().duration_since(UNIX_EPOCH).unwrap_or_default().as_nanos();
    format!("OddClipboard-once-{}-{now:x}", std::process::id())
}

fn put(pipe: &mut impl Write, kind: u8, data: &[u8]) -> io::Result<()> {
    let length = u32::try_from(data.len()).map_err(|_| io::Error::other("That is too much."))?;
    let mut message = Vec::with_capacity(data.len() + 5);
    message.push(kind);
    message.extend_from_slice(&length.to_le_bytes());
    message.extend_from_slice(data);
    pipe.write_all(&message)
}

fn get(pipe: &mut impl Read) -> io::Result<(u8, Vec<u8>)> {
    let mut head = [0; 5];
    pipe.read_exact(&mut head)?;
    let length = u32::from_le_bytes([head[1], head[2], head[3], head[4]]) as usize;
    if length > LARGEST {
        return Err(io::Error::other("OddClipboard answered something else."));
    }
    let mut data = vec![0; length];
    pipe.read_exact(&mut data)?;
    Ok((head[0], data))
}

fn question(flags: u8, folder: &str, words: &[String]) -> Vec<u8> {
    let mut data = vec![flags];
    for word in std::iter::once(folder).chain(words.iter().map(String::as_str)) {
        data.extend_from_slice(&u32::try_from(word.len()).unwrap_or(u32::MAX).to_le_bytes());
        data.extend_from_slice(word.as_bytes());
    }
    data
}

/// Runs one command, and gives its exit code.
pub fn talk(mut pipe: impl Read + Write, words: &[String]) -> io::Result<i32> {
    let (input, notes) = (io::stdin().is_terminal(), io::stderr().is_terminal());
    let output = io::stdout();
    let flags = u8::from(output.is_terminal()) | u8::from(!input) << 1 | u8::from(input && notes) << 2;
    put(&mut pipe, b'R', &question(flags, &std::env::current_dir()?.to_string_lossy(), words))?;
    let mut output = output.lock();
    loop {
        let (kind, data) = get(&mut pipe)?;
        match kind {
            // Whoever reads it may have enough, like "oddclipboard list | head -1". That is no problem.
            b'O' => match output.write_all(&data) {
                Err(e) if e.kind() == io::ErrorKind::BrokenPipe => return Ok(0),
                done => done?,
            },
            b'P' => eprintln!("{}", String::from_utf8_lossy(&data)),
            b'A' => {
                eprint!("{} [y/N] ", String::from_utf8_lossy(&data));
                let mut answer = String::new();
                io::stdin().lock().read_line(&mut answer)?;
                let yes = matches!(answer.trim().to_ascii_lowercase().as_str(), "y" | "yes");
                put(&mut pipe, if yes { b'Y' } else { b'N' }, &[])?;
            }
            b'I' => {
                let most = data.try_into().map(u64::from_le_bytes).map_err(|_| io::Error::other("OddClipboard answered something else."))?;
                send_input(&mut pipe, &mut io::stdin().lock(), most)?;
            }
            b'X' => {
                output.flush().or_else(|e| if e.kind() == io::ErrorKind::BrokenPipe { Ok(()) } else { Err(e) })?;
                return data.try_into().map(i32::from_le_bytes).map_err(|_| io::Error::other("OddClipboard answered something else."));
            }
            _ => return Err(io::Error::other("OddClipboard answered something else.")),
        }
    }
}

fn send_input(pipe: &mut impl Write, input: &mut impl Read, most: u64) -> io::Result<()> {
    let mut piece = vec![0; PIECE];
    let mut all = 0;
    loop {
        match input.read(&mut piece)? {
            0 => return put(pipe, b'E', &[]),
            count => {
                all += count as u64;
                if all > most {
                    return put(pipe, b'T', &[]);
                }
                put(pipe, b'I', &piece[..count])?;
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_name_of_the_pipe_is_that_of_the_app() {
        // The same two are in SingleInstanceTests.cs.
        assert_eq!(pipe_name(r"C:\Users\Zoë\AppData\Local\OddClipboard"), pipe_name(r"c:\users\zoë\appdata\local\oddclipboard"));
        assert_eq!(pipe_name("a"), "OddClipboard-af63dc4c8601ec8c");
    }

    #[test]
    fn the_folder_is_found_like_in_the_app() {
        let app = Path::new(r"C:\None\current\OddClipboard.exe");
        assert_eq!(find_data_folder(app, |name| (name == "LOCALAPPDATA").then(|| r"C:\L".into())), Path::new(r"C:\L\OddClipboard"));
        assert_eq!(find_data_folder(app, |name| (name == "ODDCLIPBOARD_DATA").then(|| r"D:\Mine".into())), Path::new(r"D:\Mine"));
        let root = std::env::temp_dir().join(own_pipe_name());
        std::fs::create_dir_all(&root).unwrap();
        std::fs::write(root.join(".portable"), "").unwrap();
        assert_eq!(find_data_folder(&root.join("current").join("OddClipboard.exe"), |_| Some("".into()).filter(|v: &OsString| !v.is_empty())), root.join("OddClipboard Data"));
        std::fs::remove_dir_all(root).unwrap();
    }

    #[test]
    fn messages_come_back_as_they_were() {
        let mut pipe = Vec::new();
        put(&mut pipe, b'O', "Zoë".as_bytes()).unwrap();
        assert_eq!(get(&mut pipe.as_slice()).unwrap(), (b'O', "Zoë".as_bytes().to_vec()));
        assert!(get(&mut [b'O', 255, 255, 255, 255].as_slice()).is_err());
        assert!(get(&mut [b'O', 5, 0, 0, 0, 1].as_slice()).is_err());
        assert_eq!(question(3, "C", &["list".into()]), [&[3, 1, 0, 0, 0, b'C', 4, 0, 0, 0][..], b"list"].concat());
    }

    #[test]
    fn too_much_input_is_not_sent() {
        let mut pipe = Vec::new();
        send_input(&mut pipe, &mut [1; 10].as_slice(), 10).unwrap();
        assert_eq!(pipe[pipe.len() - 5], b'E');
        pipe.clear();
        send_input(&mut pipe, &mut [1; 11].as_slice(), 10).unwrap();
        assert_eq!(pipe, [b'T', 0, 0, 0, 0]);
    }
}
