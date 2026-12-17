using System;
using System.IO;
using System.Linq;
using Grimbel.Simulation;
using taunaria.voxelnexus.core.chunk;
using UnityEngine;
using Clock = System.Diagnostics.Stopwatch;

public static partial class LandscapeCheck
{
    [UnityEditor.MenuItem("Grimbel/Trench 779")]
    public static void Trench779()
    {
        var total = Clock.StartNew();
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(VoxelNexus.Unity.HybridMesher).Assembly);
        Check(package.version == "0.2.0-v4.776.gf9eb5ba.0fa33fad", "expected V4");
        ProjectCheck.Run();
        Directory.CreateDirectory(SaveDir);
        Directory.CreateDirectory("artifacts/770");
        try
        {
            Import("missing");
            throw new InvalidOperationException("missing tile accepted");
        }
        catch (InvalidDataException e) when (e.Message.Contains("(0, 0)"))
        {
            Debug.Log("779 missing (0, 0) rejected before simulation");
        }

        var job = new Job { Site = Import("start"), Game = StartJob() };
        var baseline = StartJob();
        var reference = Import("edited");
        VerifyCells(reference, 4);
        using var display = new Surface(true);
        using var expected = new Surface(false);
        display.Refresh(job.Site, true);
        var before = display.Costs;
        var preview = Plan(job.Site.Ground, new TerrainOperation.Trench(new[]{(-6,0),(6,0)}, 3, 3));
        Check(preview.Materials.Single() == (1,0L,108L) && preview.Partition((x,z) => (x+6)/3).Count == 4,
              "T1 preview");
        VerifyCells(job.Site, 0);
        CheckPaths(job, display);
        display.Frame("779-start", 25);
        while (job.Next < 4 && job.Game.Step < 500)
        {
            var tick = job.Game.Advance(SimulationTime.StepDuration).Single();
            var control = baseline.Advance(SimulationTime.StepDuration).Single();
            Check(tick.CompletedSections.SequenceEqual(control.CompletedSections) &&
                  tick.RandomValue == control.RandomValue, "control diverged");
            if (tick.Step == 1)
            {
                display.Frame("779-pan", -40);
                Check(job.Game.Construction.Capture().Workers.All(w => w.Section == 0) &&
                      job.Next == 0 && job.Journal.Sum() == 0 && before.SequenceEqual(display.Costs),
                      "changed during approach");
                VerifyCells(job.Site, 0);
            }
            foreach (int id in tick.CompletedSections)
            {
                job.Confirm(id);
                VerifyCells(job.Site, job.Next);
                double ms = display.Refresh(job.Site);
                CheckPaths(job, display);
                Debug.Log($"779 step={job.Next} meshColliderMs={ms:F2} rebuilt={display.Rebuilt}");
                if (job.Next != 2) continue;
                display.Frame("779-half", 25);
                job.Save();
                CancelBranch();
                job = Job.Load();
                job.Confirm(id);
                Check(job.Journal.Sum() == 54 && job.Next == 2, "duplicate posting");
                VerifyCells(job.Site, 2);
                display.Refresh(job.Site, true);
                CheckPaths(job, display);
                Debug.Log("779 cancel, reload and repeated confirmation passed");
            }
        }
        Check(job.Next == 4 && job.Journal.Sum() == 108 && job.Journal.Sum()/36d == 3,
              "T1 final balance");
        Compare(job.Site.Ground, reference.Ground, "T1");
        expected.Refresh(reference, true);
        display.Match(expected, "T1");
        display.Frame("779-final", 25);
        Debug.Log("779 T1 -108 = 3 m3, 16384 costs, geometry and 4096 rays passed");

        var fresh = Import("start");
        VerifyCells(fresh, 0);
        var plateau = Plan(fresh.Ground, new TerrainOperation.Plateau((-2,-2),(2,2),34));
        var result = fresh.Ground.CreateTerrainEditor().TryCommit(plateau.Whole());
        Check(result.Status == TerrainStatus.Applied && result.Materials.Single() == (1,32L,0L), "T2");
        VerifyCells(fresh, 0, true);
        Debug.Log($"779 passed T2 +32, totalMs={total.Elapsed.TotalMilliseconds:F2} peakRSS={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}");
    }
}
