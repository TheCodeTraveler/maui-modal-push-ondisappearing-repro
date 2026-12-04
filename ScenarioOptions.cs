namespace MauiModalPushRepro;

public enum RootKind { NavigationPage, Shell }

public enum PushTrigger { FromOnDisappearingOfPoppingModal, AfterPopFinished }

public static class ScenarioOptions
{
	public static string Name { get; private set; } = "navpage-bug";
	public static RootKind Root => Name.StartsWith("shell", StringComparison.Ordinal) ? RootKind.Shell : RootKind.NavigationPage;
	public static PushTrigger Trigger => Name.EndsWith("-control", StringComparison.Ordinal) ? PushTrigger.AfterPopFinished : PushTrigger.FromOnDisappearingOfPoppingModal;

	// Launch arguments carry the scenario name: navpage-bug, shell-bug, navpage-control or shell-control.
	public static void Parse(string[] launchArguments)
	{
		var scenario = launchArguments.FirstOrDefault(static argument => argument.EndsWith("-bug", StringComparison.Ordinal) || argument.EndsWith("-control", StringComparison.Ordinal));
		if (scenario is not null)
		{
			Name = scenario;
		}
	}
}
