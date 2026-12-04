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

		if (ScenarioOptions.Trigger is PushTrigger.FromOnDisappearingOfPoppingModal)
		{
			modalA.Disappearing += (_, _) => pushOfModalBTask ??= Navigation.PushModalAsync(modalB);
		}

		await Task.Delay(TimeSpan.FromSeconds(1));
		await Navigation.PushModalAsync(modalA);
		await Task.Delay(TimeSpan.FromSeconds(1));
		await modalA.Navigation.PopModalAsync();
		await Task.Delay(TimeSpan.FromSeconds(3));

		WriteResult(didScenarioRun: true);
	}

	// A hop off the pop's call stack lets MAUI finish dismissing ModalA before ModalB is presented.
	async void OnWindowModalPopped(Page poppedModal)
	{
		events.Add($"Window.ModalPopped {((ModalPage)poppedModal).ModalName}");
		if (poppedModal != modalA || ScenarioOptions.Trigger is not PushTrigger.AfterPopFinished)
		{
			return;
		}

		await Task.Delay(TimeSpan.FromMilliseconds(300));
		pushOfModalBTask = Navigation.PushModalAsync(modalB);
	}

	void WriteResult(bool didScenarioRun)
	{
		var result = new Dictionary<string, object?>
		{
			["scenario"] = ScenarioOptions.Name,
			["didScenarioRun"] = didScenarioRun,
			["modalStack"] = Navigation.ModalStack.Select(static page => ((ModalPage)page).ModalName).ToArray(),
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
