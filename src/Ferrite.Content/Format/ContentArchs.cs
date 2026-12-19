using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

public static class ContentArchs
{
	public static readonly ContentArch[] Cooked = new ContentArch[2]
	{
		ContentArch.X64,
		ContentArch.Arm64
	};

	public static ContentArch Current => RuntimeInformation.ProcessArchitecture switch
	{
		Architecture.X64 => ContentArch.X64, 
		Architecture.Arm64 => ContentArch.Arm64, 
		_ => ContentArch.Any, 
	};

	public static CookedKind TriangleKind(ContentArch arch)
	{
		if (arch != ContentArch.X64)
		{
			return CookedKind.TriangleMeshBvh33;
		}
		return CookedKind.TriangleMeshBvh34;
	}

	public static ContentArch OfTriangleKind(CookedKind kind)
	{
		return kind switch
		{
			CookedKind.TriangleMeshBvh34 => ContentArch.X64, 
			CookedKind.TriangleMeshBvh33 => ContentArch.Arm64, 
			_ => ContentArch.Any, 
		};
	}

	public static bool IsTriangleKind(CookedKind kind)
	{
		if (kind != CookedKind.TriangleMeshBvh33)
		{
			return kind == CookedKind.TriangleMeshBvh34;
		}
		return true;
	}

	public static CookedKind Variant(CookedKind kind)
	{
		if (!IsTriangleKind(kind))
		{
			return CookedKind.None;
		}
		return kind;
	}

	public static bool IsCollisionKind(CookedKind kind)
	{
		if (kind != CookedKind.ConvexMesh && kind != CookedKind.TriangleMeshBvh33)
		{
			return kind == CookedKind.TriangleMeshBvh34;
		}
		return true;
	}

	public static CookedKind CollisionKind(CollisionShape shape, CollisionMidphase midphase)
	{
		if (shape != CollisionShape.Convex)
		{
			if (midphase != CollisionMidphase.Bvh34)
			{
				return CookedKind.TriangleMeshBvh33;
			}
			return CookedKind.TriangleMeshBvh34;
		}
		return CookedKind.ConvexMesh;
	}

	public static string Name(ContentArch arch)
	{
		return arch switch
		{
			ContentArch.X64 => "x64", 
			ContentArch.Arm64 => "arm64", 
			_ => "any", 
		};
	}

	public static bool TryParse(string name, out ContentArch arch)
	{
		switch (name)
		{
		case "x64":
			arch = ContentArch.X64;
			return true;
		case "arm64":
			arch = ContentArch.Arm64;
			return true;
		case "any":
			arch = ContentArch.Any;
			return true;
		default:
			arch = ContentArch.Any;
			return false;
		}
	}
}
