using System.Globalization;
using System.IO;
using Microsoft.VisualBasic.FileIO;

namespace ModalTesting.TestSupport;

internal static class ExportCsv
{
    public static List<Dictionary<string, string>> Read(string text)
    {
        using var reader = new TextFieldParser(new StringReader(text.TrimStart('\uFEFF'))) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false };
        reader.SetDelimiters(","); var headers = reader.ReadFields()!; var result = new List<Dictionary<string, string>>();
        while (!reader.EndOfData)
        {
            var fields = reader.ReadFields()!;
            if (fields.Length != headers.Length) throw new FormatException("CSV header/data count mismatch.");
            result.Add(headers.Zip(fields).ToDictionary(p => p.First, p => p.Second));
        }
        return result;
    }
    public static double Number(this Dictionary<string, string> row, string key) => double.Parse(row[key], CultureInfo.InvariantCulture);
}
