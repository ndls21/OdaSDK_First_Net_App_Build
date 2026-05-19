using System;
using System.Collections.Generic;

namespace OdaSdk_First_NET_App
{
  /// <summary>
  /// A triangle mesh with a single UV-mapped RGB texture, ready for PRC/PDF export.
  ///
  /// Coordinate convention:
  ///   - Positions and UVs share the same vertex index.
  ///   - Triangles are CCW-wound when viewed from outside (outward normals).
  ///   - For hard edges (e.g. a cube corner), duplicate the vertex so each face
  ///     can carry its own UV and receive its own flat normal.
  ///   - Texture is inline raw RGB (no external file); width * height * 3 bytes.
  ///   - Units are millimetres (PRC default). Scale your data before passing it in.
  /// </summary>
  public class PrcTexturedMesh
  {
    /// <summary>Flat XYZ positions: 3 floats per vertex.</summary>
    public float[] Positions { get; }

    /// <summary>Flat UV coords: 2 floats per vertex, same index as Positions.</summary>
    public float[] UVs { get; }

    /// <summary>Triangle vertex indices: 3 ints per triangle (CCW from outside).</summary>
    public int[] Triangles { get; }

    /// <summary>Inline raw RGB pixels: TextureWidth * TextureHeight * 3 bytes, row-major.</summary>
    public byte[] TextureRGB { get; }

    public int TextureWidth  { get; }
    public int TextureHeight { get; }

    public int VertexCount   => Positions.Length / 3;
    public int TriangleCount => Triangles.Length  / 3;

    public PrcTexturedMesh(
      float[] positions,
      int[]   triangles,
      float[] uvs,
      byte[]  textureRGB,
      int     textureWidth,
      int     textureHeight)
    {
      if (positions.Length % 3 != 0) throw new ArgumentException("positions length must be a multiple of 3");
      if (uvs.Length       % 2 != 0) throw new ArgumentException("uvs length must be a multiple of 2");
      if (triangles.Length % 3 != 0) throw new ArgumentException("triangles length must be a multiple of 3");
      if (textureRGB.Length != textureWidth * textureHeight * 3)
        throw new ArgumentException("textureRGB length must equal width * height * 3");

      Positions     = positions;
      UVs           = uvs;
      Triangles     = triangles;
      TextureRGB    = textureRGB;
      TextureWidth  = textureWidth;
      TextureHeight = textureHeight;
    }

    // -----------------------------------------------------------------------
    // Computed properties
    // -----------------------------------------------------------------------

    /// <summary>
    /// Computes per-vertex normals by accumulating adjacent face normals then normalising.
    /// For hard-edge models (cube), pre-split vertices per face so each face accumulates
    /// only its own triangles.
    /// </summary>
    public float[] ComputeNormals()
    {
      int n   = VertexCount;
      int t   = TriangleCount;
      var normals = new float[n * 3];

      for (int i = 0; i < t; i++)
      {
        int i0 = Triangles[i * 3], i1 = Triangles[i * 3 + 1], i2 = Triangles[i * 3 + 2];
        float ax = Positions[i1 * 3]     - Positions[i0 * 3];
        float ay = Positions[i1 * 3 + 1] - Positions[i0 * 3 + 1];
        float az = Positions[i1 * 3 + 2] - Positions[i0 * 3 + 2];
        float bx = Positions[i2 * 3]     - Positions[i0 * 3];
        float by = Positions[i2 * 3 + 1] - Positions[i0 * 3 + 1];
        float bz = Positions[i2 * 3 + 2] - Positions[i0 * 3 + 2];
        float nx = ay * bz - az * by;
        float ny = az * bx - ax * bz;
        float nz = ax * by - ay * bx;
        normals[i0 * 3]     += nx; normals[i0 * 3 + 1] += ny; normals[i0 * 3 + 2] += nz;
        normals[i1 * 3]     += nx; normals[i1 * 3 + 1] += ny; normals[i1 * 3 + 2] += nz;
        normals[i2 * 3]     += nx; normals[i2 * 3 + 1] += ny; normals[i2 * 3 + 2] += nz;
      }

      for (int i = 0; i < n; i++)
      {
        float len = (float)Math.Sqrt(
          normals[i * 3]     * normals[i * 3] +
          normals[i * 3 + 1] * normals[i * 3 + 1] +
          normals[i * 3 + 2] * normals[i * 3 + 2]);
        if (len > 1e-6f)
        {
          normals[i * 3]     /= len;
          normals[i * 3 + 1] /= len;
          normals[i * 3 + 2] /= len;
        }
      }

      return normals;
    }

    /// <summary>Axis-aligned bounding box computed from vertex positions.</summary>
    public (double minX, double minY, double minZ,
            double maxX, double maxY, double maxZ) ComputeBounds()
    {
      double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
      double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
      int n = VertexCount;
      for (int i = 0; i < n; i++)
      {
        double x = Positions[i * 3], y = Positions[i * 3 + 1], z = Positions[i * 3 + 2];
        if (x < minX) minX = x;  if (x > maxX) maxX = x;
        if (y < minY) minY = y;  if (y > maxY) maxY = y;
        if (z < minZ) minZ = z;  if (z > maxZ) maxZ = z;
      }
      return (minX, minY, minZ, maxX, maxY, maxZ);
    }

    // -----------------------------------------------------------------------
    // Factory: Minecraft grass-block cube
    //
    // Uses 24 vertices (4 per face, deliberately duplicated) so each face can
    // carry its own UV layout and receive only its own flat normal — giving
    // sharp cube edges rather than averaged corner normals.
    // -----------------------------------------------------------------------

    /// <summary>
    /// Unit cube [0,1]^3 with a 2×2 green/brown checkerboard texture.
    /// Each face is UV-mapped independently (0,0)→(1,1).
    /// </summary>
    public static PrcTexturedMesh CreateMinecraftCube()
    {
      var pos  = new List<float>();
      var uvs  = new List<float>();
      var tris = new List<int>();

      // Add a quad (2 triangles) and return without modifying captures.
      // Vertices are in CCW order when viewed from outside.
      void AddFace(
        float v0x, float v0y, float v0z,
        float v1x, float v1y, float v1z,
        float v2x, float v2y, float v2z,
        float v3x, float v3y, float v3z)
      {
        int b = pos.Count / 3;
        pos.AddRange(new[] { v0x, v0y, v0z,  v1x, v1y, v1z,  v2x, v2y, v2z,  v3x, v3y, v3z });
        uvs.AddRange(new float[] { 0, 0,  1, 0,  1, 1,  0, 1 });   // same UV layout per face
        tris.AddRange(new[] { b, b+1, b+2,  b, b+2, b+3 });
      }

      //          v0            v1            v2            v3
      AddFace(0,0,0,   1,0,0,   1,1,0,   0,1,0);   // -Z face
      AddFace(1,0,1,   0,0,1,   0,1,1,   1,1,1);   // +Z face
      AddFace(0,0,0,   0,0,1,   1,0,1,   1,0,0);   // -Y face (bottom)
      AddFace(0,1,0,   1,1,0,   1,1,1,   0,1,1);   // +Y face (top / grass)
      AddFace(0,0,1,   0,0,0,   0,1,0,   0,1,1);   // -X face
      AddFace(1,0,0,   1,0,1,   1,1,1,   1,1,0);   // +X face

      // 2×2 Minecraft-style checkerboard:  green | brown
      //                                    brown | green
      byte[] tex =
      {
         34, 139,  34,   // (0,0) forest green
        139,  90,  43,   // (1,0) saddle brown
        139,  90,  43,   // (0,1) saddle brown
         34, 139,  34,   // (1,1) forest green
      };

      return new PrcTexturedMesh(pos.ToArray(), tris.ToArray(), uvs.ToArray(), tex, 2, 2);
    }
  }
}
