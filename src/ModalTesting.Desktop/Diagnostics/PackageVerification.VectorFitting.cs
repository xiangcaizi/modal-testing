using System.IO;
using System.Numerics;
using ModalTesting.Core.Models;
using ModalTesting.Core.Units;
using ModalTesting.Desktop.ViewModels;
using ModalTesting.Storage.Projects;
using ModalTesting.Storage.Exports;

namespace ModalTesting.Desktop.Diagnostics;

internal static partial class PackageVerification
{
    private static async Task VerifyVectorFitting(string directory, PackageNoHardware hardware)
    {
        var response = new FrequencyResponse(Enumerable.Range(0, 1417).Select(i =>
        {
            var f = 23 + i * .125;
            return new FrfSample(f, new Complex(1e-9, 0) + new FittedMode(27.25, .008, 1e-7).ResponseAt(f)
                + new FittedMode(29.75, .012, -.8e-7).ResponseAt(f) + new FittedMode(89, .015, 2e-8).ResponseAt(f));
        }), FrfUnit.MetresPerNewton, UnitOrigin.Derived, "Package VF close-mode diagnostic");
        var path = Path.Combine(directory, "vector-fitting.mtproj");
        await new ProjectStore().SaveFileAsync(path, new(response, null, null, new(23, 200, CurveKind.Magnitude), null));
        var model = new MainWindowViewModel(hardware);
        try
        {
            Check(await model.OpenProjectAsync(path), model.ErrorMessage);
            model.AnalysisMethod = model.AnalysisMethods.Single(m => m.Kind == AnalysisFitKind.Advanced);
            model.AdvancedIdentification = model.ModalIdentificationMethods.Single(m => m.Method == ModalIdentificationMethod.VectorFitting);
            await model.RunAnalysisAsync(); Check(model.HasAdvancedScan && !model.HasError, model.ErrorMessage);
            foreach (var f in new[] { 27.25, 29.75, 89 })
            {
                var row = model.AdvancedRows.Where(r => r.Pole.Consecutive >= 2).MinBy(r => Math.Abs(r.Pole.FrequencyHz - f));
                Check(row is not null && Math.Abs(row.Pole.FrequencyHz - f) < .02, "VF missed a known modal pole.");
                row!.Included = true;
            }
            await model.ReconstructAdvancedAsync();
            Check(model.AdvancedModal!.RelativeError < .001, "VF complex reconstruction mismatch.");
            await model.RefineSingleAsync(SharedRefinementWeighting.EqualChannel);
            Check(model.SetSingleRefinementAdoption(true), model.SingleAdoptionDetail);
            Check(await model.SaveProjectAsync(path), model.ErrorMessage);
            Check(await model.OpenProjectAsync(path), model.ErrorMessage);
            Check(model.AdvancedIdentification.Method == ModalIdentificationMethod.VectorFitting && model.AdvancedModal!.RefinementAdopted, "VF method/adoption did not reopen.");
            model.SelectedExportSource = model.ExportSources.Single(s => s.Kind == ExportSource.AdvancedModes);
            model.ShowExportDiagnostics = true;
            model.SelectedExportContent = model.ExportContents.Single(c => c.Kind == ExportContent.Stability);
            var csv = Path.Combine(directory, "vector-fitting-scan.csv");
            Check(await model.ExportResultsAsync(csv), model.ErrorMessage);
            Check((await File.ReadAllTextAsync(csv)).Contains(AdvancedModalResult.VectorFittingAlgorithm), "VF export lost algorithm identity.");
        }
        finally { model.DisposeSignals(); }
    }
}
