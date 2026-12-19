using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Ferrite.Content;

public static class HighDescriptor
{
	public const int Floor = 10240;

	private const int DupCloexecMacOS = 67;

	private const int DupCloexecLinux = 1030;

	private static int s_state;

	private unsafe static delegate* unmanaged<int, int, nint, nint, nint, nint, nint, nint, int, int> s_fcntlStacked;

	private unsafe static delegate* unmanaged<int, int, int, int> s_fcntl;

	private unsafe static delegate* unmanaged<int, int> s_close;

	private static int s_dupCloexec;

	private static long s_moved;

	private static long s_stayed;

	public static (long Moved, long Stayed) Counts => (Moved: Interlocked.Read(in s_moved), Stayed: Interlocked.Read(in s_stayed));

	public static bool Supported => Ready();

	public unsafe static SafeFileHandle Raise(SafeFileHandle handle)
	{
		if (handle == null || handle.IsInvalid || handle.IsClosed || !Ready())
		{
			return handle;
		}
		int num = (int)handle.DangerousGetHandle();
		if (num >= 10240)
		{
			return handle;
		}
		int num2 = ((s_fcntlStacked != (delegate* unmanaged<int, int, nint, nint, nint, nint, nint, nint, int, int>)null) ? s_fcntlStacked(num, s_dupCloexec, 0, 0, 0, 0, 0, 0, 10240) : s_fcntl(num, s_dupCloexec, 10240));
		if (num2 < 10240)
		{
			if (num2 >= 0)
			{
				s_close(num2);
			}
			Interlocked.Increment(ref s_stayed);
			return handle;
		}
		handle.SetHandleAsInvalid();
		s_close(num);
		Interlocked.Increment(ref s_moved);
		return new SafeFileHandle(num2, ownsHandle: true);
	}

	private static bool Ready()
	{
		int num = Volatile.Read(in s_state);
		if (num == 0)
		{
			return Resolve();
		}
		return num > 0;
	}

	[AllowAllocations("Once, when the first descriptor is raised")]
	private unsafe static bool Resolve()
	{
		bool flag = false;
		nint handle = 0;
		bool num;
		if (!OperatingSystem.IsMacOS())
		{
			if (!OperatingSystem.IsLinux())
			{
				goto IL_008a;
			}
			num = NativeLibrary.TryLoad("libc.so.6", out handle);
		}
		else
		{
			num = NativeLibrary.TryLoad("/usr/lib/libSystem.B.dylib", out handle);
		}
		if (num && NativeLibrary.TryGetExport(handle, "fcntl", out var address) && NativeLibrary.TryGetExport(handle, "close", out var address2))
		{
			if (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
			{
				s_fcntlStacked = (delegate* unmanaged<int, int, nint, nint, nint, nint, nint, nint, int, int>)address;
			}
			else
			{
				s_fcntl = (delegate* unmanaged<int, int, int, int>)address;
			}
			s_close = (delegate* unmanaged<int, int>)address2;
			s_dupCloexec = (OperatingSystem.IsMacOS() ? 67 : 1030);
			flag = true;
		}
		goto IL_008a;
		IL_008a:
		Volatile.Write(ref s_state, flag ? 1 : (-1));
		return flag;
	}
}
