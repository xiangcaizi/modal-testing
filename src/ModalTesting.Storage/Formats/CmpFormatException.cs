namespace ModalTesting.Storage.Formats;

public sealed class CmpFormatException(int lineNumber, string message)
    : FormatException(lineNumber > 0 ? $"第 {lineNumber} 行：{message}" : message)
{
    public int LineNumber { get; } = lineNumber;
}
