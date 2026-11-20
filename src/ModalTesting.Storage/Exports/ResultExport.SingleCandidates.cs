using ModalTesting.Core.Models;

namespace ModalTesting.Storage.Exports;
public sealed partial class ResultExport
{
    private static readonly string[] SingleCandidateHeaders = ["candidate_review_algorithm", "candidate_noise_confirmed", "candidate_noise_source_fingerprint",
        "candidate_status", "candidate_recommendation_consecutive", "candidate_overall_passed", "candidate_resolved", "candidate_covered", "candidate_minimum_hz", "candidate_maximum_hz", "candidate_rows",
        "candidate_order_error", "candidate_local_error", "candidate_amplitude_supported", "candidate_modal_to_noise", "candidate_residual_to_noise", "candidate_noise_supported", "candidate_noise_unavailable",
        "candidate_std_floor", "candidate_clamped_points", "candidate_effective_averages", "candidate_reason", "candidate_fit_failure", "candidate_order_residue_real", "candidate_order_residue_imaginary", "candidate_order_upper_residual", "candidate_order_lower_residual",
        "candidate_maximum_order_error", "candidate_minimum_peak_fraction", "candidate_minimum_modal_to_noise", "candidate_maximum_residual_to_noise", "candidate_minimum_rows", "candidate_minimum_bandwidth_bins", "candidate_window_multiplier", "candidate_scope"];
    private static object?[] SingleCandidateValues(AdvancedModalResult scan, string? key)
    {
        var review = scan.CandidateReview; var e = review?.Evidence.FirstOrDefault(p=>p.PoleKey==key); var c = e?.Response;
        var p = scan.Poles.FirstOrDefault(p=>p.Key==key); var order = review?.Data.Estimates.FirstOrDefault(o=>o.Order==p?.Order); var residue = order?.Residues.FirstOrDefault(r=>r.PoleKey==key);
        return [review?.Data.Options.Algorithm, review?.Data.Options.NoiseAssumptionsConfirmed, review?.Data.NoiseSourceFingerprint,
            e?.Status.ToString(), e?.RecommendationConsecutive, e?.OverallQualityPassed, e?.Resolved, e?.BandCovered, e?.MinimumHz, e?.MaximumHz, e?.FrequencyRows,
            c?.OrderRelativeError, c?.LocalRelativeError, c?.AmplitudeSupported, c?.ModalToNoiseRatio, c?.ResidualToNoiseRatio, c?.NoiseSupported, c?.NoiseUnavailable,
            c?.NoiseFloor, c?.ClampedPoints, c?.EffectiveAverages, e?.Reason, order?.Failure, residue?.Real, residue?.Imaginary, order?.UpperResidual, order?.LowerResidual,
            SingleCandidateReview.MaximumRelativeError, SingleCandidateReview.MinimumPeakFraction, SharedCandidateReview.MinimumModalToNoise, SharedCandidateReview.MaximumResidualToNoise, SharedCandidateReview.MinimumFrequencyRows,
            SharedCandidateReview.MinimumBandwidthBins, SharedCandidateReview.HalfWidthMultiplier, "single-response-same-data-no-cross-response-mac"];
    }
}
