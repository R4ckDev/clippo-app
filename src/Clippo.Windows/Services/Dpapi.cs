using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Clippo.Services;

internal static class Dpapi
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Clippo.LocalHistory.v1");
    private static readonly byte[] ZeroBlock = new byte[65536];

    public static byte[] Protect(byte[] data) => Transform(data, true);
    public static byte[] Unprotect(byte[] data) => Transform(data, false);

    private static byte[] Transform(byte[] data, bool protect)
    {
        var input = Allocate(data);
        var entropy = Allocate(Entropy);
        DataBlob output = default;
        IntPtr description = IntPtr.Zero;
        try
        {
            var success = protect
                ? CryptProtectData(ref input, "Clippo", ref entropy, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, out description, ref entropy, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!success) throw new CryptographicException("Windows no pudo cifrar o descifrar el historial.", new Win32Exception(Marshal.GetLastWin32Error()));
            var result = new byte[output.Length];
            if (result.Length > 0) Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            Release(input);
            Release(entropy);
            if (output.Data != IntPtr.Zero) { Wipe(output); LocalFree(output.Data); }
            if (description != IntPtr.Zero) LocalFree(description);
        }
    }

    private static DataBlob Allocate(byte[] data)
    {
        var blob = new DataBlob { Length = data.Length, Data = Marshal.AllocHGlobal(Math.Max(data.Length, 1)) };
        if (data.Length > 0) Marshal.Copy(data, 0, blob.Data, data.Length);
        return blob;
    }

    private static void Release(DataBlob blob)
    {
        if (blob.Data == IntPtr.Zero) return;
        // No dejar una copia del texto en la memoria nativa temporal.
        Wipe(blob);
        Marshal.FreeHGlobal(blob.Data);
    }

    private static void Wipe(DataBlob blob)
    {
        for (var offset = 0; offset < blob.Length; offset += ZeroBlock.Length)
            Marshal.Copy(ZeroBlock, 0, IntPtr.Add(blob.Data, offset), Math.Min(ZeroBlock.Length, blob.Length - offset));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob { public int Length; public IntPtr Data; }

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob input, string description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob input, out IntPtr description, ref DataBlob entropy, IntPtr reserved, IntPtr prompt, uint flags, out DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
