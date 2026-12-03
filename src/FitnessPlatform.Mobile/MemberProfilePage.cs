using System.Net;
using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class MemberProfilePage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Entry first = new() { Placeholder = "First name" };
    private readonly Entry last = new() { Placeholder = "Last name" };
    private readonly DatePicker birth = new() { Date = null, MaximumDate = DateTime.Today };
    private readonly Entry country = new() { Placeholder = "Country code (e.g. AE)", MaxLength = 2 };
    private readonly Entry height = new() { Placeholder = "Height (cm)", Keyboard = Keyboard.Numeric };
    private readonly Entry weight = new() { Placeholder = "Weight (kg)", Keyboard = Keyboard.Numeric };
    private readonly Entry image = new() { Placeholder = "HTTPS profile image URL (optional)", Keyboard = Keyboard.Url };
    private readonly Button save;
    private readonly Border memberEditor;
    private readonly Label memberName = Heading("Member information", 22);
    private readonly Label initials = Heading("◎", 22);
    private readonly Image avatar = new() { WidthRequest = 56, HeightRequest = 56, Aspect = Aspect.AspectFill, IsVisible = false };
    private UserProfileResponse? profile;
    private bool loaded;

    public MemberProfilePage(MemberTrainingApi api) : base("My profile")
    {
        this.api = api;
        var settings = new ToolbarItem { Text = "Settings", IconImageSource = WorkoutIcon.Image("⚙", primary: true) };
        settings.Clicked += async (_, _) => await Navigation.PushAsync(new MemberAppSettingsPage(api));
        ToolbarItems.Add(settings);
        save = Action("Save profile", SaveAsync);
        save.IsEnabled = false;
        memberEditor = Card(Heading("Member information"), first, last, Text("Date of birth"), birth, country, height, weight, image, save);
        memberEditor.IsVisible = false;
        var identity = new VerticalStackLayout
        {
            Spacing = 5,
            Children = { avatar, initials, memberName }
        };
        initials.TextColor = Color.FromArgb("#A4402A");
        initials.BackgroundColor = Color.FromArgb("#F8ECE3");
        initials.Padding = new Thickness(12, 6);
        initials.HorizontalOptions = LayoutOptions.Start;
        Body.Add(Card(WorkoutIcon.Header(identity, WorkoutIcon.Create("✎", "Edit member information", () =>
        {
            memberEditor.IsVisible = !memberEditor.IsVisible;
            return Task.CompletedTask;
        }),
            WorkoutIcon.Create("↻", "Reload profile", LoadAsync))));
        Body.Add(memberEditor);
        Body.Add(Card(ExerciseSection.Band("Training progress", "↗", progress: true),
            IconRow(
                ("★", "Personal records", () => Navigation.PushAsync(new PersonalRecordsPage(api))))));
        Body.Add(Card(Heading("Member preferences"),
            IconRow(
                ("☷", "Fitness and diet", OpenPreferencesAsync),
                ("＋", "Allergies and injuries", () => Navigation.PushAsync(new PlanningIntakePage(api))),
                ("⌖", "Nearby gyms", () => Navigation.PushAsync(new NearbyGymsPage(api))))));
        Body.Add(Card(Heading("Coaching and nutrition"),
            IconRow(
                ("◎", "Trainers", () => Navigation.PushAsync(new TrainerDirectoryPage(api))),
                ("▤", "Nutrition", () => Navigation.PushAsync(new MemberNutritionPage(api))))));
        Body.Add(TextAction("Sign out", () =>
        {
            SecureStorage.Default.Remove(MainPage.MemberTokenKey);
            Window.Page = new MainPage();
            return Task.CompletedTask;
        }));
        AddResults();
    }

    private static Grid IconRow(params (string Glyph, string Label, Func<Task> Action)[] items)
    {
        var row = new Grid { ColumnSpacing = 8 };
        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            var icon = WorkoutIcon.Create(item.Glyph, item.Label, item.Action);
            icon.HorizontalOptions = LayoutOptions.Center;
            var caption = Text(item.Label);
            caption.FontSize = 12;
            caption.HorizontalTextAlignment = TextAlignment.Center;
            caption.LineBreakMode = LineBreakMode.WordWrap;
            AutomationProperties.SetIsInAccessibleTree(caption, false);
            row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            row.Add(new VerticalStackLayout { Spacing = 5, Children = { icon, caption } }, index);
        }
        return row;
    }

    private void ShowAvatar(string? imageUrl)
    {
        var photo = Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
        avatar.Source = photo is null ? null : ImageSource.FromUri(photo);
        avatar.IsVisible = photo is not null;
        initials.IsVisible = photo is null;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!loaded)
            await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        try
        {
            profile = await api.GetAsync<UserProfileResponse>("api/profiles/me");
            memberName.Text = $"{profile.FirstName} {profile.LastName}".Trim();
            initials.Text = $"{profile.FirstName.FirstOrDefault()}{profile.LastName.FirstOrDefault()}".Replace("\0", "").ToUpperInvariant();
            first.Text = profile.FirstName;
            last.Text = profile.LastName;
            birth.Date = profile.DateOfBirth?.ToDateTime(TimeOnly.MinValue);
            country.Text = profile.CountryCode;
            height.Text = profile.HeightCm?.ToString();
            weight.Text = profile.WeightKg?.ToString();
            image.Text = profile.ImageUrl;
            ShowAvatar(profile.ImageUrl);
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.NotFound)
        {
            memberEditor.IsVisible = true;
            Results.Add(Text("Complete member information to set up your profile."));
        }
        loaded = true;
        save.IsEnabled = true;
    }, "Could not load your profile. Try reloading it.");

    private async Task OpenPreferencesAsync()
    {
        if (profile is null)
        {
            Results.Children.Clear();
            Results.Add(Text("Save your member information first."));
            return;
        }
        await Navigation.PushAsync(new MemberPreferencesPage(api, profile.Id));
    }

    private Task SaveAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        var countryCode = country.Text?.Trim().ToUpperInvariant() ?? "";
        if (string.IsNullOrWhiteSpace(first.Text) || string.IsNullOrWhiteSpace(last.Text) ||
            countryCode.Length != 2 || !decimal.TryParse(height.Text, out var cm) || !decimal.TryParse(weight.Text, out var kg))
        {
            Results.Add(Text("Enter your name, two-letter country code, height and weight."));
            return;
        }
        var input = new CreateUserProfileRequest
        {
            FirstName = first.Text.Trim(), LastName = last.Text.Trim(), CountryCode = countryCode,
            DateOfBirth = birth.Date is DateTime date ? DateOnly.FromDateTime(date) : null,
            HeightCm = cm, WeightKg = kg, ImageUrl = image.Text?.Trim()
        };
        if (profile is null)
            profile = await api.PostAsync<UserProfileResponse>("api/profiles/", input);
        else
            await api.PutAsync($"api/profiles/{profile.Id}", new UpdateUserProfileRequest
            {
                FirstName = input.FirstName, LastName = input.LastName, CountryCode = input.CountryCode,
                DateOfBirth = input.DateOfBirth, HeightCm = input.HeightCm, WeightKg = input.WeightKg, ImageUrl = input.ImageUrl
            });

        memberName.Text = $"{input.FirstName} {input.LastName}";
        initials.Text = $"{input.FirstName.FirstOrDefault()}{input.LastName.FirstOrDefault()}".Replace("\0", "").ToUpperInvariant();
        memberEditor.IsVisible = false;
        ShowAvatar(input.ImageUrl);
        Results.Add(Text("Profile saved."));
    }, "Could not save your profile. Check the details and try again.");
}

internal sealed class PlanningIntakePage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Editor allergies = new() { Placeholder = "Food allergies", MaxLength = 1000, AutoSize = EditorAutoSizeOption.TextChanges };
    private readonly Editor injuries = new() { Placeholder = "Injuries or movement restrictions", MaxLength = 1000, AutoSize = EditorAutoSizeOption.TextChanges };
    private readonly Button save;
    private bool loaded;

    public PlanningIntakePage(MemberTrainingApi api) : base("Allergies and injuries")
    {
        this.api = api;
        Body.Add(Text("Enter any allergies or movement restrictions. Enter None if you have none to report."));
        Body.Add(allergies);
        Body.Add(injuries);
        Body.Add(Action("Reload", LoadAsync));
        save = Action("Save planning information", SaveAsync);
        save.IsEnabled = false;
        Body.Add(save);
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!loaded)
            await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        var intake = await api.GetAsync<MemberPlanningIntake>("api/member/planning-intake/");
        allergies.Text = intake.Allergies;
        injuries.Text = intake.Injuries;
        loaded = true;
        save.IsEnabled = true;
    }, "Could not load planning information. Save your member profile first.");

    private Task SaveAsync() => RunAsync(async () =>
    {
        await api.PutAsync("api/member/planning-intake/?preserveGym=true",
            new MemberPlanningIntake(allergies.Text, injuries.Text, null));
        Results.Children.Clear();
        Results.Add(Text("Planning information saved."));
    }, "Could not save planning information. Try again.");
}

internal sealed class NearbyGymsPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private readonly Entry address = new() { Placeholder = "City, neighbourhood or address", MaxLength = 250 };
    private readonly Entry preferred = new() { Placeholder = "Preferred gym name", MaxLength = 150 };
    private readonly Label savedGym = Text("");
    private bool loaded;

    public NearbyGymsPage(MemberTrainingApi api) : base("Nearby gyms")
    {
        this.api = api;
        Body.Add(savedGym);
        Body.Add(Text("RepPath sends the address you search for to Google Places."));
        Body.Add(address);
        Body.Add(Action("Find gyms", SearchAsync));
        Body.Add(preferred);
        Body.Add(Action("Save preferred gym", () => SaveAsync(preferred.Text)));
        Body.Add(Action("Gym equipment", () => Navigation.PushAsync(new GymEquipmentPage(api))));
        AddResults();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!loaded)
            await RunAsync(async () =>
            {
                var intake = await api.GetAsync<MemberPlanningIntake>("api/member/planning-intake/");
                preferred.Text = intake.GymName;
                savedGym.Text = intake.GymName is { Length: > 0 } name ? $"Preferred gym · {name}" : "No preferred gym saved.";
                loaded = true;
            }, "Could not load your preferred gym.");
    }

    private Task SearchAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        if (string.IsNullOrWhiteSpace(address.Text))
        {
            Results.Add(Text("Enter a city, neighbourhood or address."));
            return;
        }
        var gyms = await api.PostAsync<List<NearbyGym>>("api/member/gyms/search", new GymSearchRequest(address.Text.Trim(), null, null));
        if (gyms.Count == 0)
            Results.Add(Text("No gyms found. You can enter a gym name above."));
        foreach (var gym in gyms)
            Results.Add(Card(Heading(gym.Name), Text(gym.Address ?? ""), Action("Choose gym", () => SaveAsync(gym.Name))));
    }, "Could not search gyms. You can enter a gym name above.");

    private Task SaveAsync(string? name) => RunAsync(async () =>
    {
        await api.PutAsync("api/member/gyms/preferred", new SaveGymRequest(name));
        preferred.Text = name;
        savedGym.Text = string.IsNullOrWhiteSpace(name) ? "No preferred gym saved." : $"Preferred gym · {name}";
    }, "Could not save your gym. Try again.");
}
