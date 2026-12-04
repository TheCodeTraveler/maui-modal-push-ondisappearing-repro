using Android.App;
using Android.Content.PM;
using Android.OS;

namespace MauiModalPushRepro;

[Activity(Name = "com.example.mauimodalpushrepro.MainActivity", Exported = true, Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
	protected override void OnCreate(Bundle? savedInstanceState)
	{
		var scenario = Intent?.GetStringExtra("scenario");
		ScenarioOptions.Parse(scenario is null ? [] : [scenario]);
		base.OnCreate(savedInstanceState);
	}
}
