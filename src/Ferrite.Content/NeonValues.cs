using System.Numerics;

namespace Ferrite.Content;

public struct NeonValues
{
	public Vector4 Inner;

	public Vector4 Outer;

	public Vector4 Light;

	public readonly void Into(ref StandardSurface s)
	{
		s.Layer0 = Inner;
		s.Layer1 = Outer;
		s.Layer2 = Light;
	}

	public static NeonValues From(in StandardSurface s)
	{
		return new NeonValues
		{
			Inner = s.Layer0,
			Outer = s.Layer1,
			Light = s.Layer2
		};
	}
}
