using Utility.Progress;
using Ras.Layers;
using Utility.Logging;

namespace Examples.UpperLevel;

/// <summary>
/// Preparing a plan means puts all the data in place to run a simulation. It reduces the 
/// entire model into just the data needed for the compute engine in a single, unsolved Result.
/// This includes data stored at the project level. A prepared plan can be saved to disk as
/// a ready-to-run file (r2r). 
/// 
/// Solving a RAS Result is another way of saying running the RAS simulation, and looks different depending
/// on the source data. If solving based on a plan, the workflow will first: Load the Project which contains the 
/// specified plan. Prepare the plan for compute, then solve. The loading of the project is necessary because the
/// project records data necessary for a successful compute (projection). 
/// 
/// Alternatively, when working from a r2r file, the Project data has been preloaded into the file, so it can be computed 
/// directly. The r2r file is the saved-to-disk result of a plan which has been prepared to compute. 
/// </summary>
public static class Solving
{
    /// <summary>
    /// Solve all plans in a project. Source should be set to the project file (*.ras)
    /// </summary>
    public static void SolveAllPlansFromProject(string projectFilePath, string outputDirectory)
    {
        var pr = ProgressReporter.ConsoleWrite();
        
        //public OperationalResult TryMethodName(out result) is a recurring pattern in the RAS 2025 codebase. The operational result communicates success or failure, 
        //along with messages as simple strings, or strongly typed. OperationalResult is intended to be developer facing; a flow control utility. Progress reporter is intended and suited
        //for user facing messaging.  
        OperationResult success = Project.TryLoad(projectFilePath, out Project proj);
        if (!success)
        {
            throw new Exception(success.GetConcatenatedMessages());
        }

        for (int i = 0; i < proj.Plans.Count; i++)
        {
            var plan = proj.Plans[i];

            string targetFn = plan.DefaultReadyToRunFilename();
            targetFn = Path.Combine(outputDirectory, Path.GetFileName(targetFn));

            success = plan.TryPrepareCompute(targetFn, out Result res, pr);
            if (!success)
            {
                throw new Exception(success.GetConcatenatedMessages());
            }
            success = res.Compute(a => a.Invoke(), pr);
            if (!success)
            {
                throw new Exception(success.GetConcatenatedMessages());
            }
        }
    }

    public static void SolveSinglePlan(string projectFilePath, string planName, string outputFilePath)
    {
        var pr = ProgressReporter.ConsoleWrite();

        // Plan's don't have all the information needed to compute, so we need to load the project first.
        OperationResult success = Project.TryLoad(projectFilePath, out Project proj);
        if (!success)
        {
            throw new Exception(success.GetConcatenatedMessages());
        }

        // Project holds the plan. Get a handle on it through the project. 
        Plan? plan = proj.Plans.FirstOrDefault(p => p.Name.Equals(planName,StringComparison.InvariantCultureIgnoreCase));

        //If in the normal project structure, the method below sets the default name, which may be appropriate 
        //outputFilePath = plan.DefaultResultFilename(true);

        //preparing compute is the same as preparing a ready to run file. 
        success = plan!.TryPrepareCompute(outputFilePath, out Result res, pr);
        if (!success)
        {
            throw new Exception(success.GetConcatenatedMessages());
        }

        success = res.Compute(a => a.Invoke(), pr);
        if (!success)
        {
            throw new Exception(success.GetConcatenatedMessages());
        }

    }

    /// <summary>
    /// see Preparing.cs for examples creating a ready to run plan (r2r)
    /// </summary>
    public static void SolveFromReadyToRunPlan(string r2rPlanPath)
    {
        var pr = ProgressReporter.ConsoleWrite();

        string resultOutputPath = Path.ChangeExtension(r2rPlanPath, ".h5");
        File.Copy(r2rPlanPath, resultOutputPath);
        var res = new Result(resultOutputPath);

        OperationResult success = res.Compute(a => a.Invoke(), pr);
        if (!success)
        {
            throw new Exception(success.GetConcatenatedMessages());
        }

    }

}
