using Geospatial;
using Geospatial.Vectors;
using Geospatial.Vectors.Meshes;
using Ras.Engine;

namespace Examples.LowerLevel;

/// <summary>
/// This class shows examples of preparing and solving synthetic datasets.
/// </summary>
public static class Synthetics
{
    /// <summary>
    /// Solves a synthetic 4 cell flat mesh. diagram available in generation method.
    /// </summary>
    public static void BasicFourCellFlat(double timestep, double duration)
    {
        Mesh mesh = MeshGeneration.FourCellFlatMesh(out MeshPropertyTables props);

        //set the initial condition 
        // At 1-m^2, 1 m elev = 1m^3 volume
        // Len = 1, so area = elevation
        MeshWaterState state = new(mesh, props);
        state.SetConstantInitialState(1, 1, 1, 1);

        BoundaryCondition newBc = new()
        {
            //face indices from the four cell mesh. 
            Faces = [1, 2],
            // no need for FaceFractions on a stage BC TODO are these seconds?
            Timesteps = [0, duration],
            Values = [2, 2]
        };

        // stage boundary condition
        SolverExpSWE solver = new(mesh, props, state);
        solver.control.stepType = SolverControl.StepType.FWDBACK;
        solver.control.MaxCFL = 0.80; // default is 0.8 but what is CFL?
        solver.StageBoundaryConditions.Add(newBc);

        solver.Solve(timestep, duration);
    }

    public static void BasicFourCellFlatConstPrecip()
    {
        Mesh m = MeshGeneration.FourCellFlatMesh(out MeshPropertyTables props);
        MeshWaterState state = new(m, props);

        // Start Dry
        state.SetConstantInitialState(0, 0, 0, 0);

        // Solver
        SolverExpSWE solver = new(m, props, state);
        double duration = 3600; // [seconds]

        // Precipitation
        const float ScaleFactor = 1;
        float[] constPrecip = [0.01f]; // [ft/s]
        solver.BoundaryConditions.SetPrecipitation([0, duration],
          i => constPrecip, ScaleFactor, JaggedWeights<float>.ConstantField(m.CellCount));

        // Solve
        double dt = 0.2;
        solver.Solve(dt, duration);
    }
}