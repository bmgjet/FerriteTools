using System;

namespace Ferrite.Content;

[Flags]
public enum VertexStreams : byte
{
	None = 0,
	Color = 1,
	Uv1 = 2,
	Wind = 4,
	Fur = 8
}
