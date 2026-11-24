function [H, model, fHz] = reconstruct_model(folder, fHz)
%RECONSTRUCT_MODEL Displacement/force in m/N, s = +1i*2*pi*fHz.
% [H,model,fHz] = reconstruct_model(folder) uses the exported frequency grid.
% [H,model] = reconstruct_model(folder,fHz) uses specified in-band frequencies.
% Calling without outputs also plots measured/model magnitude and phase.
if nargin < 1, folder = fileparts(mfilename('fullpath')); end
model = jsondecode(fileread(fullfile(folder, 'model.json')));
assert(strcmp(model.schema,'modal-dynamics-v1') && strcmp(model.response_unit,'m/N'), 'Unsupported model schema or units');
useExportGrid = nargin < 2;
if useExportGrid
    data = readtable(fullfile(folder, 'frf.csv'));
    fHz = data.frequency_hz;
end
fHz = fHz(:);
assert(all(isfinite(fHz) & fHz > 0 & fHz >= model.minimum_hz & fHz <= model.maximum_hz), 'Frequencies must be positive and within the fitted band');
s = 1i*2*pi*fHz;
H = model.upper_residual_m_per_n + model.lower_residual_m_per_n_s2 ./ (s.^2);
for i = 1:numel(model.modes)
    mode = model.modes(i);
    p = complex(mode.pole_real_per_s, mode.pole_imaginary_per_s);
    r = complex(mode.residue_real_m_per_n_s, mode.residue_imaginary_m_per_n_s);
    H = H + r./(s-p) + conj(r)./(s-conj(p));
end
if useExportGrid
    expected = complex(data.model_real_m_per_n, data.model_imaginary_m_per_n);
    assert(max(abs(H-expected)) <= 1e-10*max(abs(expected)) + 1e-30, 'Reconstruction differs from frf.csv');
end
if isfield(model,'real_modal') && ~isempty(model.real_modal)
    Hmck = model.upper_residual_m_per_n + model.lower_residual_m_per_n_s2 ./ (s.^2);
    for i = 1:numel(model.real_modal.parameters)
        p = model.real_modal.parameters(i);
        if isempty(p.mass_kg) && p.static_compliance_m_per_n == 0, continue; end
        Hmck = Hmck + p.input_gain*p.response_gain ./ (p.mass_kg*s.^2 + p.damping_n_s_per_m*s + p.stiffness_n_per_m);
    end
    assert(max(abs(Hmck-H)) <= 1e-10*max(abs(H)) + 1e-30, 'm/c/k plus participation gains differ from pole model');
    H = Hmck;
end
if nargout == 0
    fprintf('Result: %s; Review: %s\n', model.result_origin, model.review_status);
    subplot(2,1,1); plot(fHz,abs(H)); ylabel('Magnitude (m/N)'); xlabel('Frequency (Hz)');
    subplot(2,1,2); plot(fHz,angle(H)*180/pi); ylabel('Phase (deg)'); xlabel('Frequency (Hz)');
    if useExportGrid
        measured = complex(data.measured_real_m_per_n,data.measured_imaginary_m_per_n);
        subplot(2,1,1); hold on; plot(fHz,abs(measured)); hold off; legend('Model','Measured');
        subplot(2,1,2); hold on; plot(fHz,angle(measured)*180/pi); hold off; legend('Model','Measured');
    end
end
end
