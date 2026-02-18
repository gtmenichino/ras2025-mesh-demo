using Examples.Resources;
using Geospatial.GDALAssist;

namespace Examples;

class Program
{
    /// Set this to the project directory of the RAS 2025 Berryessa Dam Breach example dataset. 
    public static BerryessaExampleDataHelper BerryessaData = new("path/to/example/data");

    /// Test any example function by adding it to this method.
    static void Main(string[] args)
    {
        // This initialization must occur before utilizing any GDAL functionality. 
        GDALSetup.InitializeMultiplatform("C:\\GDAL");
    }
}