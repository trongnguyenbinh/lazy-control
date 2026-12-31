param([switch]$Delete)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$rules = [ordered]@{
    'LazyControl.Tests.*' = '\ALazyControl\.Tests\..+\z'
    'LazyControl-T<random>' = '\ALazyControl-T[0-9a-f]{12}4[0-9a-f]{3}[89ab][0-9a-f]{2}\z'
}

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class LazyControlKeyNames
{
    private const string Provider = "Microsoft Software Key Storage Provider";
    private const int Silent = 0x40;
    private const int NoMoreItems = unchecked((int)0x8009002A);

    public static string[] Read()
    {
        IntPtr provider;
        Marshal.ThrowExceptionForHR(NCryptOpenStorageProvider(out provider, Provider, 0));
        var state = IntPtr.Zero;
        try
        {
            var names = new List<string>();
            while (true)
            {
                IntPtr key;
                var result = NCryptEnumKeys(provider, null, out key, ref state, Silent);
                if (result == NoMoreItems) return names.ToArray();
                Marshal.ThrowExceptionForHR(result);
                names.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(key)));
                NCryptFreeBuffer(key);
            }
        }
        finally
        {
            if (state != IntPtr.Zero) NCryptFreeBuffer(state);
            NCryptFreeObject(provider);
        }
    }

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptOpenStorageProvider(out IntPtr provider, string name, int flags);

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptEnumKeys(IntPtr provider, string scope, out IntPtr key, ref IntPtr state, int flags);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptFreeBuffer(IntPtr buffer);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptFreeObject(IntPtr provider);
}
'@

$names = [LazyControlKeyNames]::Read()
foreach ($rule in $rules.GetEnumerator()) {
    $found = @($names -cmatch $rule.Value)
    "$($rule.Key): $($found.Count) found"
    if (-not $Delete) { continue }
    $deleted = 0
    foreach ($name in $found) {
        try {
            $key = [System.Security.Cryptography.CngKey]::Open($name)
            try { $key.Delete() } finally { $key.Dispose() }
            $deleted++
        }
        catch { Write-Warning "$name was not deleted: $($_.Exception.Message)" }
    }
    "$($rule.Key): $deleted deleted"
}
if (-not $Delete) { 'Dry run, nothing was deleted. Run again with -Delete to delete these keys.' }
