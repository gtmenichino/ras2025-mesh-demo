using Geospatial;
using Geospatial.Rasters;
using Geospatial.Vectors;

namespace Examples.LowerLevel;

/// <summary>
/// This class provides examples of creating synthetic terrain data in-memory 
/// </summary>
public static class TerrainGeneration
{
    public static IResample<float> EggCarton(Extent ext)
    {
        return new FunctionalResampler<float>(ext, Constants.NoDataF,
          p =>
          {
              double sinx = Math.Sin(p.X);
              double siny = Math.Sin(p.Y);
              double A = -1 * Math.Abs(sinx * siny);
              double B = -.2 * Math.Abs(sinx);
              double C = -.2 * Math.Abs(siny);
              return (float)Math.Min(Math.Min(A, B), C);
          });
    }
}