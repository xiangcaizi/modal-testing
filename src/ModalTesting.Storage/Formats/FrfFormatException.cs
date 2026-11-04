namespace ModalTesting.Storage.Formats;

public sealed class FrfFormatException(int lineNumber, string reason)
    : FormatException(lineNumber > 0 ? $"第 {lineNumber} 行：{reason}" : reason)
{
    public int LineNumber { get; } = lineNumber;
}
