using ModalTesting.Core.Models;

namespace ModalTesting.Desktop.ViewModels;

public sealed partial class MainWindowViewModel
{
    private ModalIdentificationOption advancedIdentification = new(ModalIdentificationMethod.Lscf, "LSCF · 多项式识别");
    public IReadOnlyList<ModalIdentificationOption> ModalIdentificationMethods { get; } =
        [new(ModalIdentificationMethod.Lscf, "LSCF · 多项式识别"), new(ModalIdentificationMethod.VectorFitting, "VF · 极点迁移")];
    public ModalIdentificationOption AdvancedIdentification
    {
        get => advancedIdentification;
        set
        {
            if (!IsBusy && value is not null && ModalIdentificationMethods.Contains(value) && Set(ref advancedIdentification, value))
                RefreshAdvancedCommands();
        }
    }
    public string AdvancedStabilityName => (AdvancedModal?.Options.MethodLabel ?? "模态") + " 稳定图";
}
