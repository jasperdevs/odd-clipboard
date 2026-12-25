//! The few things that only Windows itself can say or do. All unsafe code of the command is here.

use std::ffi::c_void;
use std::fs::{File, OpenOptions};
use std::io::{self, Read, Write};
use std::os::windows::fs::OpenOptionsExt;
use std::os::windows::io::AsRawHandle;
use std::os::windows::process::CommandExt;
use std::path::Path;
use std::process::{Child, Command, Stdio};
use std::ptr::null_mut;
use std::time::{Duration, Instant};

type Handle = *mut c_void;

#[link(name = "kernel32")]
unsafe extern "system" {
    fn SetConsoleCtrlHandler(handler: Option<unsafe extern "system" fn(u32) -> i32>, add: i32) -> i32;
    fn SetHandleInformation(handle: Handle, mask: u32, flags: u32) -> i32;
    fn WaitNamedPipeW(name: *const u16, milliseconds: u32) -> i32;
    fn GetCurrentProcess() -> Handle;
    fn CloseHandle(handle: Handle) -> i32;
    fn LocalFree(memory: *mut c_void) -> *mut c_void;
}

#[link(name = "advapi32")]
unsafe extern "system" {
    fn GetSecurityInfo(
        handle: Handle,
        kind: u32,
        what: u32,
        owner: *mut *mut c_void,
        group: *mut *mut c_void,
        access: *mut *mut c_void,
        audit: *mut *mut c_void,
        all: *mut *mut c_void,
    ) -> u32;
    fn OpenProcessToken(process: Handle, access: u32, token: *mut Handle) -> i32;
    fn GetTokenInformation(token: Handle, what: u32, to: *mut c_void, size: u32, needed: *mut u32) -> i32;
    fn EqualSid(a: *const c_void, b: *const c_void) -> i32;
    fn IsWellKnownSid(sid: *const c_void, kind: i32) -> i32;
}

#[link(name = "user32")]
unsafe extern "system" {
    fn AllowSetForegroundWindow(process: u32) -> i32;
}

unsafe extern "system" fn stopped(_: u32) -> i32 {
    std::process::exit(130)
}

pub fn end_with_130_after_ctrl_c() {
    // SAFETY: the handler is a function of this program and stays there.
    unsafe { SetConsoleCtrlHandler(Some(stopped), 1) };
}

/// Starts the app without a window, for one command.
pub fn start(app: &Path, pipe: &str) -> io::Result<Child> {
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;
    // Without this it would keep the pipes of this terminal, and "oddclipboard start | more" would wait forever.
    for handle in [io::stdin().as_raw_handle(), io::stdout().as_raw_handle(), io::stderr().as_raw_handle()] {
        // SAFETY: only takes a mark off a handle that this process has. Wrong ones give an error, which doesn't matter.
        unsafe { SetHandleInformation(handle, 1, 0) };
    }
    Command::new(app).args(["--serve", pipe]).stdin(Stdio::null()).stdout(Stdio::null()).stderr(Stdio::null()).creation_flags(CREATE_NO_WINDOW).spawn()
}

/// Whether an app or a command holds the lock of the data folder.
pub fn is_locked(lock: &Path) -> bool {
    const SHARING_VIOLATION: i32 = 32;
    File::open(lock).is_err_and(|e| e.raw_os_error() == Some(SHARING_VIOLATION))
}

/// The way to the app. Only a pipe that this user made is one.
pub struct Pipe(File);

impl Pipe {
    /// None when there is none. While there `may_come` one, it waits.
    pub fn open(name: &str, mut may_come: impl FnMut() -> bool) -> Result<Option<Self>, String> {
        const NOT_THERE: i32 = 2;
        const BUSY: i32 = 231;
        const SECURITY_IDENTIFICATION: u32 = 0x0001_0000;
        let path = format!(r"\\.\pipe\{name}");
        let wide: Vec<u16> = path.encode_utf16().chain([0]).collect();
        let began = Instant::now();
        loop {
            // The other side may see who this is, and no more.
            match OpenOptions::new().read(true).write(true).security_qos_flags(SECURITY_IDENTIFICATION).open(&path) {
                Ok(file) if is_ours(&file) => {
                    // Whoever types is in front, and passes that on. Without it the window of the app would not get the keys.
                    // SAFETY: takes a number.
                    unsafe { AllowSetForegroundWindow(u32::MAX) };
                    return Ok(Some(Self(file)));
                }
                Ok(_) => return Err("Another user of this computer answers in the place of OddClipboard.".into()),
                Err(e) if e.raw_os_error() == Some(BUSY) && began.elapsed() < Duration::from_secs(10) => {
                    // SAFETY: the name ends with a zero and lives longer than the call.
                    unsafe { WaitNamedPipeW(wide.as_ptr(), 1000) };
                }
                Err(e) if e.raw_os_error() == Some(NOT_THERE) => {
                    if !may_come() || began.elapsed() > Duration::from_secs(20) {
                        return Ok(None);
                    }
                    std::thread::sleep(Duration::from_millis(5));
                }
                Err(e) => return Err(format!("OddClipboard can't be reached: {e}")),
            }
        }
    }
}

impl Read for Pipe {
    fn read(&mut self, to: &mut [u8]) -> io::Result<usize> {
        self.0.read(to)
    }
}

impl Write for Pipe {
    fn write(&mut self, from: &[u8]) -> io::Result<usize> {
        self.0.write(from)
    }

    fn flush(&mut self) -> io::Result<()> {
        self.0.flush()
    }
}

/// Whether the user of this process owns the pipe. Somebody else could have made one with this name to read along.
fn is_ours(file: &File) -> bool {
    const KERNEL_OBJECT: u32 = 6;
    const OWNER: u32 = 1;
    const TOKEN_QUERY: u32 = 8;
    const TOKEN_USER: u32 = 1;
    const TOKEN_OWNER: u32 = 4;
    const BUILTIN_ADMINISTRATORS: i32 = 26;
    let (mut owner, mut all, mut token) = (null_mut(), null_mut(), null_mut());
    // SAFETY: all pointers are to variables here. Both structures begin with a pointer to a SID that lies in the same
    // block, which is aligned for pointers. What Windows allocated is given back once, after its last use.
    unsafe {
        if GetSecurityInfo(file.as_raw_handle(), KERNEL_OBJECT, OWNER, &raw mut owner, null_mut(), null_mut(), null_mut(), &raw mut all) != 0 {
            return false;
        }
        // An administrator who started the app as one. Whoever is that can read everything here anyway.
        let mut ours = IsWellKnownSid(owner, BUILTIN_ADMINISTRATORS) != 0;
        if OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &raw mut token) != 0 {
            // For an administrator both are different, and what they make belongs to one or the other.
            for what in [TOKEN_USER, TOKEN_OWNER] {
                let mut block = [null_mut::<c_void>(); 32];
                let mut needed = 0;
                #[allow(clippy::cast_possible_truncation)]
                let size = size_of_val(&block) as u32;
                ours |= GetTokenInformation(token, what, block.as_mut_ptr().cast(), size, &raw mut needed) != 0 && EqualSid(owner, block[0]) != 0;
            }
            CloseHandle(token);
        }
        LocalFree(all);
        ours
    }
}
