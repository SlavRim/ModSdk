using System.Globalization;

namespace SlavRim.ModTool.Infrastructure;

public sealed class CommandLine
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.OrdinalIgnoreCase);

    public static CommandLine Parse(IEnumerable<string> arguments)
    {
        var result = new CommandLine();
        var list = arguments.ToList();

        for (var index = 0; index < list.Count; index++)
        {
            var token = list[index];
            if (!token.StartsWith("--", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Unexpected argument '{token}'. Options start with --.");
            }

            var body = token[2..];
            if (body.Length == 0)
            {
                throw new InvalidOperationException("Empty option name.");
            }

            string name;
            string value;
            var equals = body.IndexOf('=');
            if (equals >= 0)
            {
                name = body[..equals];
                value = body[(equals + 1)..];
            }
            else
            {
                name = body;
                if (index + 1 < list.Count && !list[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    value = list[++index];
                }
                else
                {
                    value = "true";
                }
            }

            if (!result._values.TryGetValue(name, out var values))
            {
                values = new List<string>();
                result._values[name] = values;
            }

            values.Add(value);
        }

        return result;
    }

    public bool Has(string name) => _values.ContainsKey(name);

    public string? Get(string name) =>
        _values.TryGetValue(name, out var values) && values.Count > 0 ? values[^1] : null;

    public IReadOnlyList<string> GetAll(string name) =>
        _values.TryGetValue(name, out var values) ? values : Array.Empty<string>();

    public bool GetBool(string name) =>
        Has(name) && !string.Equals(Get(name), "false", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<string> GetList(string name) =>
        GetAll(name)
            .SelectMany(value => value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToArray();

    public int? GetInt(string name)
    {
        var value = Get(name);
        if (value is null)
        {
            return null;
        }

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)
            ? result
            : throw new InvalidOperationException($"--{name} must be an integer, not '{value}'.");
    }
}
