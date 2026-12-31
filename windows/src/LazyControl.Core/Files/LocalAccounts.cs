using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace LazyControl.Core;

public static class LocalAccounts
{
    private const uint ReadLocal = 1;
    private const int AccountDomain = 5;
    private static readonly Lazy<SecurityIdentifier> ThisPc = new(Read, LazyThreadSafetyMode.PublicationOnly);

    [StructLayout(LayoutKind.Sequential)]
    private struct Attributes
    {
        public uint Length;
        public nint Root, Name;
        public uint Flags;
        public nint Security, Quality;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccountDomainInfo
    {
        public ushort NameLength, NameRoom;
        public nint Name, Identifier;
    }

    public static SecurityIdentifier Domain => ThisPc.Value;

    private static SecurityIdentifier Read()
    {
        Check(LsaOpenPolicy(0, new(), ReadLocal, out var policy));
        try
        {
            Check(LsaQueryInformationPolicy(policy, AccountDomain, out var info));
            try { return new(Marshal.PtrToStructure<AccountDomainInfo>(info).Identifier); }
            finally { _ = LsaFreeMemory(info); }
        }
        finally
        {
            _ = LsaClose(policy);
        }
    }

    private static void Check(uint status)
    {
        if (status != 0) throw new Win32Exception(LsaNtStatusToWinError(status));
    }

    [DllImport("advapi32.dll")]
    private static extern uint LsaOpenPolicy(nint computer, in Attributes attributes, uint access, out nint policy);

    [DllImport("advapi32.dll")]
    private static extern uint LsaQueryInformationPolicy(nint policy, int kind, out nint info);

    [DllImport("advapi32.dll")]
    private static extern uint LsaFreeMemory(nint info);

    [DllImport("advapi32.dll")]
    private static extern uint LsaClose(nint policy);

    [DllImport("advapi32.dll")]
    private static extern int LsaNtStatusToWinError(uint status);
}
