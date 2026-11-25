function [H, model, fHz, system] = reconstruct_matrix_model(folder, fHz)
% Full receptance H(response,input,frequency). SI m/N, positive axes.
% system contains retained modal Mq,Cq,Kq,Phi and state matrices A,B,C,D.
% Residual terms are frequency-band corrections, NOT a full time-domain model.
if nargin < 1 || isempty(folder), folder = fileparts(mfilename('fullpath')); end
model = jsondecode(fileread(fullfile(folder,'model.json')));
assert(strcmp(model.schema,'modal-matrix-dynamics-v1'),'Unsupported matrix schema');
verifyGrid = nargin < 2 || isempty(fHz);
if verifyGrid
    data = readtable(fullfile(folder,'frf.csv'),'VariableNamingRule','preserve');
    fHz = unique(data.frequency_hz);
end
fHz = fHz(:);
assert(all(isfinite(fHz) & fHz >= model.minimum_hz & fHz <= model.maximum_hz),'Outside fitted band');
d = numel(model.coordinates); n = numel(model.modes);
H = complex(zeros(d,d,numel(fHz)));
for k = 1:numel(fHz)
    s = 1i*2*pi*fHz(k);
    for i = 1:d
        for j = 1:d
            cellIndex = (i-1)*d+j;
            H(i,j,k) = model.residuals.upper_m_per_n(cellIndex) + model.residuals.lower_m_per_n_s2(cellIndex)/s^2;
        end
    end
    for r = 1:n
        m = model.modes(r);
        if isempty(m.mass_kg)
            assert(~any(m.static_vector_sqrt_m_per_n),'Missing mass for nonzero mode');
            continue;
        end
        phi = m.shape(:);
        H(:,:,k) = H(:,:,k) + (phi*phi.')/(m.mass_kg*s^2+m.damping_n_s_per_m*s+m.stiffness_n_per_m);
    end
end
if verifyGrid
    maximum = 0;
    for row = 1:height(data)
        k = find(fHz==data.frequency_hz(row),1);
        actual = H(data.response_index(row)+1,data.excitation_index(row)+1,k);
        saved = complex(data.fitted_real(row),data.fitted_imaginary(row));
        error = abs(actual-saved);
        assert(error <= 1e-16+1e-9*abs(saved),'Matrix reconstruction mismatch');
        maximum = max(maximum,error);
    end
    fprintf('Validated %d matrix samples; max difference %.6g m/N\n',height(data),maximum);
end
fprintf('Review status: %s\n',model.review_status);
system = [];
if all(arrayfun(@(m) ~isempty(m.mass_kg),model.modes))
    system.Mq = diag([model.modes.mass_kg]);
    system.Cq = diag([model.modes.damping_n_s_per_m]);
    system.Kq = diag([model.modes.stiffness_n_per_m]);
    system.Phi = zeros(d,n);
    for r = 1:n, system.Phi(:,r) = model.modes(r).shape(:); end
    system.A = [zeros(n),eye(n);-system.Mq\system.Kq,-system.Mq\system.Cq];
    system.B = [zeros(n,d);system.Mq\system.Phi.'];
    system.C = [system.Phi,zeros(d,n)];
    system.D = zeros(d);
end
if nargout == 0
    figure('Name','Coupled receptance matrix');
    for i=1:d
        for j=1:d
            subplot(d,d,(i-1)*d+j); plot(fHz,abs(squeeze(H(i,j,:))));
            xlabel('Hz'); ylabel('m/N'); title(sprintf('H%d%d',i,j)); grid on;
        end
    end
end
end
