using Geospatial.GDALAssist;
using Geospatial.Vectors;
using Geospatial.Vectors.Topology;
using H5Assist.VB;
using Ras.Layers;
using Ras.Migration;
using RasMapperLib;
using RasMapperLib.Mesh;
using System.IO;
using Utility.Extensions;
using Utility.Progress;

namespace Examples.LowerLevel
{
    /// <summary>
    /// Backports a 2025 RAS Mesh to Version 6 format.
    /// </summary>
    internal class MeshExport
    {
        public string Source { get; set; }
        public string Destination { get; set; }
        public string Name { get; set; }
        public bool Force { get; set; }
        public bool UseExact { get; set; }

        /// <summary>
        /// Exports a Mesh object to a v6-format HDF geometry file.
        /// </summary>
        public static bool ExportToV6(
            Mesh mesh,
            string destinationPath,
            string meshName,
            SharedData.EnumUnits units = SharedData.EnumUnits.USCustomary)
        {
            MeshFV2D meshFV2D = GeoConverter.Convert(mesh);
            RASGeometry rASGeometry = RASGeometry.CreateEmpty(destinationPath, meshName, units);
            rASGeometry.D2FlowArea.AddFeature(meshFV2D);
            rASGeometry.MeshPerimeters.Feature(0);
            rASGeometry.MeshPerimeters.SetFeature(0, meshFV2D.Perimeter);
            rASGeometry.Save();

            double[,] array = new double[meshFV2D.NonVirtualCellCount, 2];
            for (int i = 0; i < meshFV2D.NonVirtualCellCount; i++)
            {
                RasMapperLib.Mesh.Cell cell = meshFV2D.Cell(i);
                array[i, 0] = cell.Point.X;
                array[i, 1] = cell.Point.Y;
            }

            using H5Writer h5Writer = new H5Writer(destinationPath);
            h5Writer.WriteArray("/Geometry/2D Flow Areas/Cell Info", new int[1, 2] { { 0, meshFV2D.NonVirtualCellCount } });
            h5Writer.WriteArray("/Geometry/2D Flow Areas/Cell Points", array);
            return true;
        }

        /// <summary>
        /// Extracts the outer perimeter polygon coordinates from a Mesh.
        /// Returns an array of (X, Y) pairs from the RasMapperLib perimeter polygon.
        /// </summary>
        public static double[][] ExtractPerimeterCoordinates(Mesh mesh)
        {
            MeshFV2D meshFV2D = GeoConverter.Convert(mesh);
            var perimeter = meshFV2D.Perimeter;
            var coords = new List<double[]>();
            foreach (var pt in perimeter)
            {
                coords.Add(new[] { pt.X, pt.Y });
            }
            return coords.ToArray();
        }

        public bool Execute()
        {
            ProgressReporter progressReporter = ProgressReporter.ConsoleWrite();
            GDALSetup.InitializeMultiplatform();
            if (!File.Exists(Source))
            {
                progressReporter.ReportMessage("Source file does not exist: " + Source.InDoubleQuotes());
                return false;
            }
            bool flag = File.Exists(Destination);
            if (flag && !Force)
            {
                progressReporter.ReportMessage("Destination file exists: " + Destination.InDoubleQuotes() + ". Rerun with '--force' if you wish to overwrite it.");
                return false;
            }
            if (flag && Force)
            {
                File.Delete(Destination);
                progressReporter.ReportMessage("Destination file deleted: " + Destination.InDoubleQuotes());
            }
            Geometry geometry = new Geometry(Source);
            Mesh finalMesh = null;
            if (!UseExact)
            {
                if (!geometry.TopologyLayer.Topology.BuildConceptualMesh(out var _, out finalMesh).Result)
                {
                    progressReporter.ReportMessage("Mesh compute failed.");
                    return false;
                }
            }
            else
            {
                if (geometry.FlowAreaLayer.Features.Count == 0)
                {
                    progressReporter.ReportMessage("Option 'UseExact' was specified, but no mesh was found.");
                    return false;
                }
                finalMesh = geometry.FlowAreaLayer[0].Mesh;
            }

            return ExportToV6(finalMesh, Destination, "Exported 2025 Mesh");
        }
    }
}
