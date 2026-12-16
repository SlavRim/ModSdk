using System.CommandLine;

namespace SlavRim.ModTool.Cli;

/// <summary>Thrown for problems the user can fix; printed as a one-line error without a stack trace.</summary>
public sealed class ToolException(string message) : Exception(message);

public static class CommandExtensions
{
    /// <summary>
    /// Sets the command's action, reporting expected failures as a single "error:" line.
    /// Set RIM_MOD_TOOL_DEBUG=1 to see stack traces.
    /// </summary>
    public static Command WithAction(this Command command, Func<ParseResult, int> action)
    {
        command.SetAction(result =>
        {
            try
            {
                return action(result);
            }
            catch (Exception exception) when (exception is ToolException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"error: {exception.Message}");
                if (Environment.GetEnvironmentVariable("RIM_MOD_TOOL_DEBUG") is "1" or "true")
                {
                    Console.Error.WriteLine(exception);
                }

                return 1;
            }
        });

        return command;
    }

    public static Command With(this Command command, params Symbol[] symbols)
    {
        foreach (var symbol in symbols)
        {
            switch (symbol)
            {
                case Option option:
                    command.Options.Add(option);
                    break;
                case Argument argument:
                    command.Arguments.Add(argument);
                    break;
                default:
                    throw new ArgumentException($"Unsupported symbol {symbol.GetType().Name}.", nameof(symbols));
            }
        }

        return command;
    }
}
