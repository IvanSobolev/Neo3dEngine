using System.Reflection;
using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// The few Linux libc calls the terminal input providers need (termios, raw reads, evdev ioctl).
/// Constants are the asm-generic values (x86, x64, ARM, ARM64, RISC-V, LoongArch).
/// </summary>
internal static class LibC
{
    private const string Library = "libc";

    public const int StdIn = 0;
    public const int StdOut = 1;

    public const int EAGAIN = 11;
    public const int EACCES = 13;

    public const int O_RDONLY = 0;
    public const int O_NONBLOCK = 0x800;
    public const int O_CLOEXEC = 0x80000;

    public const int TCSANOW = 0;

    static LibC()
    {
        // "libc" alone does not resolve on every distro (on glibc libc.so is a linker script), so try the real sonames.
        try
        {
            NativeLibrary.SetDllImportResolver(typeof(LibC).Assembly, Resolve);
        }
        catch (InvalidOperationException)
        {
            // A resolver is already registered for this assembly; keep the default probing.
        }
    }

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (name != Library) return IntPtr.Zero;

        foreach (string candidate in new[] { "libc.so.6", "libc.musl-x86_64.so.1", "libc.musl-aarch64.so.1", "libc.so" })
        {
            if (NativeLibrary.TryLoad(candidate, out IntPtr handle)) return handle;
        }
        return IntPtr.Zero;
    }

    [DllImport(Library, SetLastError = true)]
    public static extern int isatty(int fd);

    [DllImport(Library, SetLastError = true)]
    public static extern int tcgetattr(int fd, [Out] byte[] termios);

    [DllImport(Library, SetLastError = true)]
    public static extern int tcsetattr(int fd, int optionalActions, [In] byte[] termios);

    [DllImport(Library, SetLastError = true)]
    public static extern nint read(int fd, ref byte buffer, nint count);

    [DllImport(Library, SetLastError = true)]
    public static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport(Library, SetLastError = true)]
    public static extern int close(int fd);

    [DllImport(Library, SetLastError = true)]
    public static extern int ioctl(int fd, nuint request, [Out] byte[] argument);
}
