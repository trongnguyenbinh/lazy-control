using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace LazyControl.Core;

public static class UserSecret
{
    private const int NoQuestions = 1;

    public static string Protect(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            return Convert.ToBase64String(Call(bytes, CryptProtectData) ?? throw new Win32Exception(Marshal.GetLastPInvokeError()));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public static string Unprotect(string text)
    {
        try
        {
            return Encoding.UTF8.GetString(Call(Convert.FromBase64String(text), CryptUnprotectData) ?? throw new InvalidDataException("The secret is not readable."));
        }
        catch (FormatException)
        {
            throw new InvalidDataException("The secret is not readable.");
        }
    }

    private static byte[]? Call(byte[] bytes, Conversion convert)
    {
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        var output = new Blob();
        try
        {
            var input = new Blob { Length = bytes.Length, Data = pin.AddrOfPinnedObject() };
            if (!convert(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, NoQuestions, ref output)) return null;
            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            pin.Free();
            if (output.Data != IntPtr.Zero) LocalFree(output.Data);
        }
    }

    private delegate bool Conversion(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Length;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
