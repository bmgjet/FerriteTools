using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace Ferrite.Content;

public static class ShaderDeclarations
{
	private const string Resource = "Ferrite.Content.colour-properties.tsv";

	private static readonly Dictionary<ulong, DeclaredSpace> Spaces = Load();

	public static DeclaredSpace SpaceOf(ReadOnlySpan<byte> shaderPath, ReadOnlySpan<byte> property)
	{
		if (!Spaces.TryGetValue(Key(shaderPath, property), out var value))
		{
			return DeclaredSpace.Unknown;
		}
		return value;
	}

	public static bool Lists(ReadOnlySpan<byte> shaderPath)
	{
		return Spaces.ContainsKey(Key(shaderPath, default));
	}

	public static DeclaredSpace SpaceOf(in CookedRenderMaterial m, ReadOnlySpan<byte> property)
	{
		return SpaceOf(m.String(m.Header.ShaderPath), property);
	}

	public static Vector4 Decode(in CookedRenderMaterial m, ReadOnlySpan<byte> property, Vector4 value)
	{
		if (SpaceOf(in m, property) == DeclaredSpace.AsSaved)
		{
			return new Vector4(MathF.Max(value.X, 0f), MathF.Max(value.Y, 0f), MathF.Max(value.Z, 0f), value.W);
		}
		return new Vector4(StandardSurface.Linear(value.X), StandardSurface.Linear(value.Y), StandardSurface.Linear(value.Z), value.W);
	}

	public static Vector4 BaseColor(in CookedRenderMaterial m)
	{
		ReadOnlySpan<byte> property;
		if (m.TryGetConstant("_Color"u8, out var constant))
		{
			property = "_Color"u8;
		}
		else
		{
			property = (m.TryGetConstant("_BaseColor"u8, out constant) ? "_BaseColor"u8 : default(ReadOnlySpan<byte>));
		}
		if (property.IsEmpty || SpaceOf(in m, property) != DeclaredSpace.AsSaved)
		{
			return m.Header.BaseColor;
		}
		return new Vector4(Math.Clamp(constant.Value.X, 0f, 1f), Math.Clamp(constant.Value.Y, 0f, 1f), Math.Clamp(constant.Value.Z, 0f, 1f), constant.Value.W);
	}

	private static ulong Key(ReadOnlySpan<byte> shaderPath, ReadOnlySpan<byte> property)
	{
		ulong num = 14695981039346656037uL;
		ReadOnlySpan<byte> readOnlySpan = shaderPath;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			byte b = readOnlySpan[i];
			num = (num ^ b) * 1099511628211L;
		}
		num = (num ^ 0) * 1099511628211L;
		ReadOnlySpan<byte> readOnlySpan2 = property;
		for (int i = 0; i < readOnlySpan2.Length; i++)
		{
			byte b2 = readOnlySpan2[i];
			num = (num ^ b2) * 1099511628211L;
		}
		return num;
	}

	[AllowAllocations("Reading the declarations, once")]
	internal static DeclaredSpace SpaceOf(string type, string attributes)
	{
		string[] array = attributes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (Array.IndexOf(array, "Gamma") >= 0)
		{
			return DeclaredSpace.Srgb;
		}
		if (type.Equals("Vector", StringComparison.OrdinalIgnoreCase))
		{
			return DeclaredSpace.AsSaved;
		}
		if (type.Equals("Color", StringComparison.OrdinalIgnoreCase))
		{
			if (Array.IndexOf(array, "HDR") < 0)
			{
				return DeclaredSpace.Srgb;
			}
			return DeclaredSpace.AsSaved;
		}
		return DeclaredSpace.Unknown;
	}

	[AllowAllocations("Reading the declarations, once")]
	private static Dictionary<ulong, DeclaredSpace> Load()
	{
		using Stream stream = typeof(ShaderDeclarations).Assembly.GetManifestResourceStream("Ferrite.Content.colour-properties.tsv") ?? throw new InvalidOperationException("Ferrite.Content.colour-properties.tsv isn't embedded in " + typeof(ShaderDeclarations).Assembly.GetName().Name);
		using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8);
		Dictionary<ulong, DeclaredSpace> dictionary = new Dictionary<ulong, DeclaredSpace>(1024);
		while (true)
		{
			string text = streamReader.ReadLine();
			if (text == null)
			{
				break;
			}
			if (text.Length == 0 || text[0] == '#')
			{
				continue;
			}
			string[] array = text.Split('\t');
			if (array.Length >= 4)
			{
				DeclaredSpace declaredSpace = SpaceOf(array[2], array[3]);
				byte[] bytes = Encoding.UTF8.GetBytes(array[0]);
				dictionary[Key(bytes, default)] = DeclaredSpace.Unknown;
				if (declaredSpace != DeclaredSpace.Unknown)
				{
					dictionary[Key(bytes, Encoding.UTF8.GetBytes(array[1]))] = declaredSpace;
				}
			}
		}
		return dictionary;
	}
}
