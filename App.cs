using Microsoft.Maui.Controls;

namespace MauiModalPushRepro;

public class App : Application
{
	protected override Window CreateWindow(IActivationState? activationState)
	{
		var rootPage = new RootPage();
		Page windowPage = ScenarioOptions.Root == RootKind.Shell
			? new Shell { Items = { new ShellContent { Content = rootPage } } }
			: new NavigationPage(rootPage);

		var window = new Window(windowPage);
		rootPage.AttachedWindow = window;
		return window;
	}
}
