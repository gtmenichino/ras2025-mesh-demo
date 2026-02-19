namespace Examples.Resources;

/// <summary>
/// Helper class to get the paths to the Berryessa Dam Breach Study example data
/// </summary>
public class BerryessaExampleDataHelper(string studyDirectory)
{
    //Projections
    public const string WktProj = """PROJCS["NAD_1983_StatePlane_California_II_FIPS_0402_Feet",GEOGCS["GCS_North_American_1983",DATUM["D_North_American_1983",SPHEROID["GRS_1980",6378137.0,298.257222101004]],PRIMEM["Greenwich",0.0],UNIT["Degree",0.0174532925199433]],PROJECTION["Lambert_Conformal_Conic"],PARAMETER["False_Easting",6561666.667],PARAMETER["False_Northing",1640416.667],PARAMETER["Central_Meridian",-122.0],PARAMETER["Standard_Parallel_1",39.8333333333333],PARAMETER["Standard_Parallel_2",38.3333333333333],PARAMETER["Latitude_Of_Origin",37.6666666666667],UNIT["US survey foot",0.304800609601219]]""";
    public const string Proj4 = """+proj=lcc +lat_0=37.6666666666667 +lon_0=-122 +lat_1=39.8333333333333 +lat_2=38.3333333333333 +x_0=2000000.0001016 +y_0=500000.0001016 +datum=NAD83 +units=us-ft +no_defs""";
    public const int EpsgProj = 2226;
    public string BerryessaDamBreachStudyDirectory { get; } = studyDirectory;
    public string ResultPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Results" + Path.PathSeparator + "Dam Break.h5"; }
    public string TerrainPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Terrains" + Path.PathSeparator + "Terrain.h5"; }
    public string TerrainSourceTiffPath1 { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Terrains" + Path.PathSeparator + "Terrain.Terrain.USGS_13_n39w122_20240313.tif"; }
    public string TerrainSourceTiffPath2 { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Terrains" + Path.PathSeparator + "Terrain.Terrain.USGS_13_n39w123_20240313.tif"; }
    public string PlanPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Plans" + Path.PathSeparator + "Dam Break.h5"; }
    public string ProjectPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Berryessa 2025 Dambreak.ras"; }
    public string GeometryPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Geometries" + Path.PathSeparator + "Base Geometry.h5"; }
    public string BoundaryConditionsPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Boundary Conditions" + Path.PathSeparator + "US Inflow.h5"; }
    public string ClassificationsPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Surface Layers" + Path.PathSeparator + "Classifications.h5"; }
    public string NValuePath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Surface Layers" + Path.PathSeparator + "N Values.h5"; }
    public string NLCDTiffPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Surface Layers" + Path.PathSeparator + "nlcd_clipped.tif"; }
    public string R2R_PlanPath { get => BerryessaDamBreachStudyDirectory + Path.PathSeparator + "Plans" + Path.PathSeparator + "Dam Break.r2r.h5"; }
}
