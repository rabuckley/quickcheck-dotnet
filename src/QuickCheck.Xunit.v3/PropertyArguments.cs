using System.Text;

namespace QuickCheck.Xunit;

internal sealed class PropertyArguments
{
    private readonly string[] _names;

    public PropertyArguments(string[] names, object?[] values)
    {
        _names = names;
        Values = values;
    }

    public object?[] Values { get; }

    public override string ToString() => Format(ValueFormatter.Format);

    public string Format(Func<object?, string> formatValue)
    {
        if (Values.Length == 0)
        {
            return "(no arguments)";
        }

        var text = new StringBuilder();

        for (var i = 0; i < Values.Length; i++)
        {
            if (i > 0)
            {
                text.Append(", ");
            }

            text.Append(_names[i]).Append(" = ").Append(formatValue(Values[i]));
        }

        return text.ToString();
    }
}
