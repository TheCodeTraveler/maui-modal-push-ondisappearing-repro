namespace MauiModalPushRepro;

public enum RootKind { NavigationPage, Shell }

public enum PushTrigger { FromDisappearingOfPoppingModal, AfterPopFinished }

public static class ScenarioOptions
{
	public const string EnvironmentVariableName = "C05_SCENARIO";

	public static string Name { get; private set; } = "navpage-bug";
	public static RootKind Root => Name.StartsWith("shell", StringComparison.Ordinal) ? RootKind.Shell : RootKind.NavigationPage;
	public static bool IsModalPushedOnRoutedPage => Name.StartsWith("shell-pushed", StringComparison.Ordinal);
	public static PushTrigger Trigger => Name.EndsWith("-control", StringComparison.Ordinal) ? PushTrigger.AfterPopFinished : PushTrigger.FromDisappearingOfPoppingModal;

	// The leg is one of navpage-bug, shell-bug, shell-pushed-bug, navpage-control, shell-control or shell-pushed-control.
	// iOS forwards only --app-arg= values to Main, so the iOS entry point passes NSProcessInfo arguments and CI also sets C05_SCENARIO.
	public static void Parse(IEnumerable<string> launchArguments)
	{
		var candidates = launchArguments.Append(Environment.GetEnvironmentVariable(EnvironmentVariableName) ?? string.Empty);
		var scenario = candidates.LastOrDefault(static argument => argument.EndsWith("-bug", StringComparison.Ordinal) || argument.EndsWith("-control", StringComparison.Ordinal));
		if (scenario is not null)
		{
			Name = scenario;
		}
	}
}
