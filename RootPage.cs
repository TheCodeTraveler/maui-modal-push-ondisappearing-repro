using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;

namespace MauiModalPushRepro;

public sealed class RootPage : ContentPage
{
	readonly ModalPage modalA = new("ModalA");
	readonly ModalPage modalB = new("ModalB");
	readonly List<string> events = [];
	bool hasStarted;
	Task? pushOfModalBTask;

	public RootPage()
	{
		Content = new Label { Text = "Root", AutomationId = "Root" };
	}

	public Window? AttachedWindow { get; set; }

	protected override async void OnAppearing()
	{
		base.OnAppearing();
		if (hasStarted)
		{
			return;
		}
		hasStarted = true;

		try
		{
			await RunScenarioAsync();
		}
		catch (Exception exception)
		{
			events.Add($"scenario threw {exception.GetType().Name}: {exception.Message}");
			WriteResult(didScenarioRun: false);
		}
	}

	async Task RunScenarioAsync()
	{
		var window = AttachedWindow ?? throw new InvalidOperationException("The window was not created.");
		window.ModalPushed += (_, args) => events.Add($"Window.ModalPushed {((ModalPage)args.Modal).ModalName}");
		window.ModalPopped += (_, args) => OnWindowModalPopped(args.Modal);

		if (ScenarioOptions.Trigger is PushTrigger.FromDisappearingOfPoppingModal)
		{
			modalA.Disappearing += (_, _) => pushOfModalBTask ??= Navigation.PushModalAsync(modalB);
		}

		await Task.Delay(TimeSpan.FromSeconds(1));
		if (ScenarioOptions.IsModalPushedOnRoutedPage)
		{
			await RunOnRoutedPageAsync();
		}
		else
		{
			await Navigation.PushModalAsync(modalA);
			await Task.Delay(TimeSpan.FromSeconds(1));
			await modalA.Navigation.PopModalAsync();
			PushModalBIfPopFinished();
		}

		await Task.Delay(TimeSpan.FromSeconds(3));
		WriteResult(didScenarioRun: true);
	}

	// A modal pushed over a routed page and popped with ".." reaches ShellSection.PrepareCurrentStackForBeingReplaced; a root-only Shell does not.
	async Task RunOnRoutedPageAsync()
	{
		Routing.RegisterRoute("detail", typeof(ContentPage));
		Routing.RegisterRoute("modala", new FixedPageRouteFactory(modalA));
		Shell.SetPresentationMode(modalA, PresentationMode.Modal);

		await Shell.Current.GoToAsync("detail");
		await Task.Delay(TimeSpan.FromSeconds(1));
		await Shell.Current.GoToAsync("modala");
		await Task.Delay(TimeSpan.FromSeconds(1));
		await Shell.Current.GoToAsync("..");
		PushModalBIfPopFinished();
	}

	void PushModalBIfPopFinished()
	{
		if (ScenarioOptions.Trigger is PushTrigger.AfterPopFinished)
		{
			pushOfModalBTask = Navigation.PushModalAsync(modalB);
		}
	}

	void OnWindowModalPopped(Page poppedModal)
	{
		events.Add($"Window.ModalPopped {((ModalPage)poppedModal).ModalName}");
	}

	void WriteResult(bool didScenarioRun)
	{
		var result = new Dictionary<string, object?>
		{
			["scenario"] = ScenarioOptions.Name,
			["didScenarioRun"] = didScenarioRun,
			["root"] = AttachedWindow?.Page?.GetType().Name,
			["mauiVersion"] = typeof(Application).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
			["modalStack"] = (AttachedWindow?.Page ?? this).Navigation.ModalStack.Select(static page => ((ModalPage)page).ModalName).ToArray(),
			["pushOfModalBStatus"] = pushOfModalBTask?.Status.ToString() ?? "NotStarted",
			["modalBAppearingCount"] = modalB.AppearingCount,
			["modalBDisappearingCount"] = modalB.DisappearingCount,
			["modalBIsLoaded"] = modalB.IsLoaded,
			["events"] = events.ToArray(),
		};

		Console.WriteLine($"C05 RESULT {JsonSerializer.Serialize(result)}");
		Console.Out.Flush();
		Environment.Exit(0);
	}
}

sealed class FixedPageRouteFactory(Page page) : RouteFactory
{
	public override Element GetOrCreate() => page;

	public override Element GetOrCreate(IServiceProvider services) => page;
}

public sealed class ModalPage : ContentPage
{
	public ModalPage(string modalName)
	{
		ModalName = modalName;
		Content = new Label { Text = modalName, AutomationId = modalName };
	}

	public string ModalName { get; }

	public int AppearingCount { get; private set; }

	public int DisappearingCount { get; private set; }

	protected override void OnAppearing()
	{
		base.OnAppearing();
		AppearingCount++;
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		DisappearingCount++;
	}
}
