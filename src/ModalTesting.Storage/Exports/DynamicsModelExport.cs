using System.Numerics;
using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Exports;

public enum DynamicsResultSelection { Original, Refinement, RealModal }

/// <summary>A point/direction-specific receptance model, independent of the adopted-result switch.</summary>
public sealed class DynamicsModelExport
{
    public SharedModalRefinement? ComplexFit {get;}
    public IReadOnlyList<RealModalBounds> AppliedBounds=>RealFit?.Bounds??ComplexFit?.Bounds??[];
    public IReadOnlyList<RealModalBoundary> Boundaries=>RealFit?.Boundaries??ComplexFit?.Boundaries??[];
    public string? SolverStop=>RealFit?.StopDescription??ComplexFit?.StopDescription;
    public int? SolverIterations=>RealFit?.Data.Iterations??ComplexFit?.Data.Iterations;
    public string? SeedSource=>RealFit?.Data.SeedSource??(ComplexFit is not { } c?null:c.Data.SearchSettings?.SeedSource==ComplexModalSeedSource.PreviousComplex?"previous-complex":"original");
    public double? InitialObjectiveError=>RealFit?.Data.InitialRelativeError??ComplexFit?.Data.InitialWeightedError;
    public string? SearchObjective=>RealFit is not null?"普通复数最小二乘":ComplexFit is not { } c?null:c.Data.Weighting==SharedRefinementWeighting.H1OutputNoise?"H1 噪声加权最小二乘":"普通复数最小二乘";
    public const string Schema = "modal-dynamics-v1";
    public sealed record Mode(int Number, double FrequencyHz, double DampingRatio, double PoleRealPerSecond,
        double PoleImaginaryPerSecond, double ResidueRealMPerNs, double ResidueImaginaryMPerNs,
        double? EffectiveMassKg, double? EffectiveStiffnessNPerM, double? EffectiveDampingNsPerM, string PhysicalParameterStatus);

    public DynamicsModelExport(Measurement measurement, DynamicsResultSelection selection)
    {
        if (!Enum.IsDefined(selection)) throw new ArgumentException("请选择原识别、复数精修或实模态结果。");
        var result = measurement.Data.AdvancedModal ?? throw new ArgumentException("当前测量没有高级识别结果。");
        if (result.Selected.Count == 0) throw new ArgumentException("请先选择模态并完成重构。");
        var refinement = selection == DynamicsResultSelection.Refinement
            ? result.Refinement ?? throw new ArgumentException("当前测量尚无精修结果。") : null;
        ComplexFit=refinement;
        RealFit = selection == DynamicsResultSelection.RealModal ? result.RealModal ?? throw new ArgumentException("当前测量尚无实模态结果。") : null;
        Definition = measurement.Definition;
        EquivalentParameters = SingleFrfParameters.Calculate(result, Definition, selection switch
        { DynamicsResultSelection.RealModal => SingleModalResultKind.RealModal, DynamicsResultSelection.Refinement => SingleModalResultKind.ComplexRefinement, _ => SingleModalResultKind.Original });
        Selection = selection;
        ResultOrigin = RealFit is not null ? "real-modal" : refinement is null ? "original-identification" : "refinement";
        Algorithm = RealFit?.Data.Algorithm ?? refinement?.Data.Algorithm ?? result.AlgorithmId;
        IdentificationAlgorithm = result.AlgorithmId;
        InputFingerprint = result.SourceFingerprint;
        InputSource = result.Input.Source;
        MinimumHz = result.Options.MinimumHz; MaximumHz = result.Options.MaximumHz;
        UpperResidualMPerN = RealFit is { } rm ? rm.Data.ForcePolarity*rm.Data.UpperResidual : refinement?.Data.Channels[0].UpperResidual ?? result.UpperResidual;
        LowerResidualMPerNs2 = RealFit is { } lm ? lm.Data.ForcePolarity*lm.Data.LowerResidual : refinement?.Data.Channels[0].LowerResidual ?? result.LowerResidual;
        RelativeComplexError = (RealFit?.RelativeError ?? refinement?.RelativeErrors[0] ?? result.RelativeError)!.Value;
        Adopted = RealFit is null && (refinement is null ? !result.RefinementAdopted : result.RefinementAdopted);
        AdoptionEligible = refinement is null ? null : result.CanAdoptRefinement;
        ReviewStatus = RealFit is { } real ? real.NeedsReview ? "needs-review" : "same-data-fit-satisfied" : refinement is null ? "not-evaluated" : result.CanAdoptRefinement ? "eligible-for-adoption" : "needs-review";
        ReviewReason = RealFit is { } rf ? string.Join("；",rf.ReviewReasons) : refinement is null ? "原重构；未进行精修复核。" : string.Join("；",refinement.Review.Poles.Select(p=>p.Reason).Distinct());
        ReviewDetails = RealFit?.ReviewReasons ?? refinement?.Review.Poles.Select(p => p.Reason).Distinct().ToArray() ?? [];
        Stop = RealFit?.Data.Stop.ToString() ?? refinement?.Data.Stop.ToString();
        Measured = result.Band;
        Fitted = RealFit?.Samples ?? refinement?.Samples[0] ?? result.Samples;
        if (RealFit is { } realFit)
        {
            Modes = Array.AsReadOnly(realFit.Parameters.Select((m,i)=>
            {
                var w=2*Math.PI*m.FrequencyHz;var wd=w*Math.Sqrt(1-m.DampingRatio*m.DampingRatio);
                var pointEquivalent=realFit.Data.Basis==RealModalBasis.DrivingPoint;
                return new Mode(i+1,m.FrequencyHz,m.DampingRatio,-m.DampingRatio*w,wd,0,
                    -realFit.Data.ForcePolarity*m.StaticCompliance*w*w/(2*wd),pointEquivalent?m.MassKg:null,pointEquivalent?m.StiffnessNPerM:null,pointEquivalent?m.DampingNsPerM:null,
                    pointEquivalent?"declared-driving-point":"unit-mass-normalization-see-real-modal-parameters");
            }).ToArray());
            return;
        }
        var direct = IsDrivingPoint(Definition);
        Modes = Array.AsReadOnly(result.Selected.Select((r, i) =>
        {
            var f = refinement?.Data.Poles[i].FrequencyHz ?? result.SelectedPoles[i].FrequencyHz;
            var z = refinement?.Data.Poles[i].DampingRatio ?? result.SelectedPoles[i].DampingRatio;
            var residue = refinement?.Data.Channels[0].Residues[i] ?? r;
            var w = 2 * Math.PI * f; var wd = w * Math.Sqrt(1 - z * z);
            var alpha = -2 * wd * residue.Imaginary;
            // Only discard roundoff, never project an arbitrary complex mode onto a real oscillator.
            var realMode = Math.Abs(residue.Real) <= 1e-8 * Math.Abs(residue.Imaginary);
            var status = !direct ? "point-or-direction-not-driving-point" : !realMode ? "complex-mode" : alpha <= 0 ? "nonpositive-modal-coefficient" : "available";
            double? mass = null, stiffness = null, damping = null;
            if (status == "available")
            {
                var m = 1 / alpha; var k = m * w * w; var c = 2 * z * w * m;
                if (new[] { m, k, c }.All(v => double.IsFinite(v) && v > 0)) { mass = m; stiffness = k; damping = c; }
                else status = "outside-numerical-range";
            }
            return new Mode(i + 1, f, z, -z * w, wd, residue.Real, residue.Imaginary, mass, stiffness, damping, status);
        }).ToArray());
    }
    private static bool IsDrivingPoint(MeasurementDefinition d)
    {
        var a = d.Response; var b = d.Excitation;
        if (a.Code.Length == 0 || a.Code != b.Code || a.Direction == MeasurementDirection.Unknown || a.Direction != b.Direction) return false;
        return a.XMetres is null || b.XMetres is null || (a.XMetres == b.XMetres && a.YMetres == b.YMetres && a.ZMetres == b.ZMetres);
    }
    public MeasurementDefinition Definition { get; }
    public IReadOnlyList<SingleFrfParameter> EquivalentParameters { get; }
    public RealModalFit? RealFit { get; }
    public DynamicsResultSelection Selection { get; }
    public string ResultOrigin { get; }
    public string Algorithm { get; }
    public string IdentificationAlgorithm { get; }
    public string InputFingerprint { get; }
    public string InputSource { get; }
    public double MinimumHz { get; }
    public double MaximumHz { get; }
    public double UpperResidualMPerN { get; }
    public double LowerResidualMPerNs2 { get; }
    public double RelativeComplexError { get; }
    public bool Adopted { get; }
    public bool? AdoptionEligible { get; }
    public string ReviewStatus { get; }
    public string ReviewReason { get; }
    public IReadOnlyList<string> ReviewDetails { get; }
    public string? Stop { get; }
    public IReadOnlyList<Mode> Modes { get; }
    public IReadOnlyList<FrfSample> Measured { get; }
    public IReadOnlyList<FrfSample> Fitted { get; }
    public string PhysicalParameterUnavailableReason => string.Join("；", Modes.Where(m => m.EffectiveMassKg is null)
        .Select(m => DynamicsTableText.PhysicalReason(m.PhysicalParameterStatus)).Distinct());

    public Complex ResponseAt(double frequencyHz)
    {
        if (!double.IsFinite(frequencyHz) || frequencyHz <= 0) throw new ArgumentException("重构频率须为正数（Hz）。");
        var s = new Complex(0, 2 * Math.PI * frequencyHz);
        return Modes.Aggregate(new Complex(UpperResidualMPerN, 0) + LowerResidualMPerNs2 / (s * s), (sum, m) =>
        {
            var p = new Complex(m.PoleRealPerSecond, m.PoleImaginaryPerSecond);
            var r = new Complex(m.ResidueRealMPerNs, m.ResidueImaginaryMPerNs);
            return sum + r / (s - p) + Complex.Conjugate(r) / (s - Complex.Conjugate(p));
        });
    }
    public object Metadata => new
    {
        schema = Schema, result_origin = ResultOrigin, algorithm = Algorithm, identification_algorithm = IdentificationAlgorithm,
        input_fingerprint = InputFingerprint, input_source = InputSource,
        measurement_id = Definition.Id, measurement_name = Definition.Name,
        response = Point(Definition.Response), excitation = Point(Definition.Excitation),
        quantity = "displacement-per-force", response_unit = "m/N", frequency_unit = "Hz", pole_unit = "1/s", residue_unit = "m/(N*s)",
        convention = "s = +j*2*pi*f; H(s) = sum(R/(s-p) + conj(R)/(s-conj(p))) + U + L/s^2",
        minimum_hz = MinimumHz, maximum_hz = MaximumHz, upper_residual_m_per_n = UpperResidualMPerN, lower_residual_m_per_n_s2 = LowerResidualMPerNs2,
        relative_complex_error = RelativeComplexError, adopted = Adopted, adoption_eligible = AdoptionEligible,
        review_status = ReviewStatus, review_reason = ReviewReason, review_details = ReviewDetails, refinement_stop = Stop,
        physical_parameter_policy = RealFit?.Interpretation ?? "Only collocated, same signed direction, positive real-mode coefficient; relative real-residue tolerance 1e-8. Otherwise null, never zero. Effective point-normalized values, not structural mass.",
        complex_refinement = ComplexFit is not { } complex ? null : new {algorithm=complex.Data.Algorithm,search_settings=complex.Data.SearchSettings,seeds=complex.Data.Seeds,initial_objective_error=complex.Data.InitialWeightedError,weighting=complex.Data.Weighting.ToString(),stop=complex.Data.Stop.ToString(),applied_bounds=complex.Bounds,boundary_states=complex.Boundaries,initialization_notes=complex.InitializationNotes},
        real_modal = RealFit is not { } real ? null : new { basis=real.Data.Basis.ToString(), interpretation=real.Interpretation,
            equation="m*qdd + c*qd + k*q = input_gain*F; x = sum(response_gain*q) + residual_response; use raw U,L above once",
            force_polarity=real.Data.ForcePolarity, seed_source=real.Data.SeedSource, iterations=real.Data.Iterations,
            algorithm=real.Data.Algorithm, stop=real.Data.Stop.ToString(), stop_description=real.StopDescription, initial_relative_error=real.Data.InitialRelativeError,
            search_settings=real.Data.SearchSettings, applied_bounds=real.Bounds, boundary_states=real.Boundaries, seeds=real.Data.Seeds, initialization_notes=real.InitializationNotes,
            parameters=real.Parameters.Select(p=>new { number=p.Number,frequency_hz=p.FrequencyHz,damping_ratio=p.DampingRatio,static_compliance_m_per_n=p.StaticCompliance,mass_kg=p.MassKg,
                damping_n_s_per_m=p.DampingNsPerM,stiffness_n_per_m=p.StiffnessNPerM,input_gain=p.InputGain,response_gain=p.ResponseGain }).ToArray() },
        modes = Modes.Select(m => new { number = m.Number, frequency_hz = m.FrequencyHz, damping_ratio = m.DampingRatio,
            pole_real_per_s = m.PoleRealPerSecond, pole_imaginary_per_s = m.PoleImaginaryPerSecond,
            residue_real_m_per_n_s = m.ResidueRealMPerNs, residue_imaginary_m_per_n_s = m.ResidueImaginaryMPerNs,
            effective_mass_kg = m.EffectiveMassKg, effective_stiffness_n_per_m = m.EffectiveStiffnessNPerM, effective_damping_n_s_per_m = m.EffectiveDampingNsPerM,
            physical_parameter_status = m.PhysicalParameterStatus }).ToArray()
    };
    private static object Point(MeasurementPoint p) => new { code = p.Code, direction = p.Direction.ToString(), x_m = p.XMetres, y_m = p.YMetres, z_m = p.ZMetres };
}
