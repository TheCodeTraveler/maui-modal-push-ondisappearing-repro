using System.Text.Json;

namespace MauiModalPushRepro;

public static class ScenarioLog
{
	// Set by RootPage so a crash report can show the modal stack without a reference to the page.
	public static Func<IReadOnlyDictionary<string, object?>>? DescribeState { get; set; }

	public static void Event(string text)
	{
		Console.WriteLine($"C05 EVENT {ScenarioOptions.Name} {text}");
		Console.Out.Flush();
	}

	// A crash on Apple platforms terminates the process before the RESULT line is printed, so the report has to be written live.
	public static void Crash(Exception exception)
	{
		var report = new Dictionary<string, object?>
		{
			["scenario"] = ScenarioOptions.Name,
			["exceptionType"] = exception.GetType().FullName,
			["message"] = exception.Message,
			["topFrames"] = (exception.StackTrace ?? string.Empty).Split('\n').Take(6).Select(static frame => frame.Trim()).ToArray(),
		};

		try
		{
			if (DescribeState?.Invoke() is { } state)
			{
				foreach (var (key, value) in state)
				{
					report[key] = value;
				}
			}
		}
		catch (Exception describeException)
		{
			report["describeStateThrew"] = describeException.GetType().Name;
		}

		Console.WriteLine($"C05 CRASH {ScenarioOptions.Name} {JsonSerializer.Serialize(report)}");
		Console.Out.Flush();
	}
}
