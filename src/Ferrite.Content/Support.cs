// Support stubs for the ported Ferrite.Content readers: the attributes/helpers the decompiled engine
// code expects that live outside the content assembly (Ferrite.Annotations / Facepunch helpers).
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Ferrite.Content;

/// <summary>No-op allocation-hint attribute (the engine's own carries a reason string only).</summary>
[AttributeUsage(AttributeTargets.All, AllowMultiple = false)]
internal sealed class AllowAllocationsAttribute : Attribute
{
    public AllowAllocationsAttribute(string reason) { }
}

/// <summary>Process environment switches (FERRITE_* env vars), as in Ferrite.Annotations.</summary>
internal static class EnvironmentSwitches
{
    public static string Get(string name) => System.Environment.GetEnvironmentVariable(name) ?? "";
    public static bool Flag(string name)
    {
        string v = Get(name);
        return v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>The engine's Lock helper surface (EnterScope), as used by BucketFiles.</summary>
internal sealed class Lock
{
    public Scope EnterScope() => new Scope(this);

    internal sealed class Scope : IDisposable
    {
        private readonly Lock _owner;
        internal Scope(Lock owner) { _owner = owner; System.Threading.Monitor.Enter(owner); }
        public void Dispose() => System.Threading.Monitor.Exit(_owner);
    }
}

/// <summary>ASCII span/string comparison helpers (the engine's Facepunch Ascii helper surface).</summary>
internal static class Ascii
{
    public static bool Equals(ReadOnlySpan<byte> a, string b)
    {
        if (b == null) return false;
        return a.SequenceEqual(Encoding.UTF8.GetBytes(b));
    }

    public static bool Equals(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) => a.SequenceEqual(b);

    public static bool EqualsIgnoreCase(string a, ReadOnlySpan<byte> b)
    {
        if (a == null) return false;
        return IgnoreCase(Encoding.UTF8.GetBytes(a), b);
    }

    public static bool EqualsIgnoreCase(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) => IgnoreCase(a, b);

    public static bool EqualsIgnoreCase(ReadOnlySpan<byte> a, string b)
    {
        if (b == null) return false;
        return IgnoreCase(a, Encoding.UTF8.GetBytes(b));
    }

    static bool IgnoreCase(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            byte x = Upper(a[i]), y = Upper(b[i]);
            if (x != y) return false;
        }
        return true;
    }

    static byte Upper(byte c) => c >= (byte)'a' && c <= (byte)'z' ? (byte)(c - 32) : c;

    public static bool IsValid(string s)
    {
        if (s == null) return false;
        foreach (char c in s) if (c > 127) return false;
        return true;
    }

    public static bool IsValid(ReadOnlySpan<byte> b)
    {
        foreach (byte c in b) if (c > 127) return false;
        return true;
    }
}