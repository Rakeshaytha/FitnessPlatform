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
    private readonly Entry weight = new() { Keyboard = Keyboard.Numeric };
    private readonly MemberPhotoPicker image = new("Profile photo");
    private readonly Button save;
    private readonly Border memberEditor;
    private readonly Label memberName = Heading("Member information", 22);
    private readonly Label membershipLabel = new() { FontSize = 12, FontAttributes = FontAttributes.Bold };
    private readonly Border membershipBadge = new()
    {
        HorizontalOptions = LayoutOptions.Start,
        Padding = new Thickness(9, 4),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
    };
    private readonly Label initials = Heading("◎", 22);
    private readonly Image avatar = new() { WidthRequest = 56, HeightRequest = 56, Aspect = Aspect.AspectFill, IsVisible = false };
    private MemberAppSettings memberSettings = new();
    private UserProfileResponse? profile;
    private bool loaded;

    public MemberProfilePage(MemberTrainingApi api, Func<Task> refreshTabAvatars) : base("My profile")
    {
        this.api = api;
        var back = WorkoutIcon.Create("←", "Back to previous screen", async () =>
        {
            await Navigation.PopModalAsync();
            await refreshTabAvatars();
        });
        back.BackgroundColor = Colors.Transparent;
        var title = Heading("My profile", 19);
        title.VerticalOptions = LayoutOptions.Center;
        NavigationPage.SetTitleView(this, new HorizontalStackLayout { Spacing = 8, Children = { back, title } });
        save = Action("Save profile", SaveAsync);
        save.IsEnabled = false;
        memberEditor = Card(Heading("Member information"), first, last, Text("Date of birth"), birth, country, height, weight, image, save);
        memberEditor.IsVisible = false;
        Body.Children.RemoveAt(0);
        var avatarContent = new Grid { WidthRequest = 56, HeightRequest = 56, Children = { avatar, initials } };
        var avatarRing = new Border
        {
            WidthRequest = 60, HeightRequest = 60, Padding = 0,
            BackgroundColor = KineticLogPage.Raised, Stroke = new SolidColorBrush(KineticLogPage.Lime), StrokeThickness = 2,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 30 },
            Content = avatarContent
        };
        avatar.Clip = new Microsoft.Maui.Controls.Shapes.EllipseGeometry(new Point(28, 28), 28, 28);
        initials.TextColor = KineticLogPage.Lime;
        initials.HorizontalTextAlignment = TextAlignment.Center;
        initials.VerticalTextAlignment = TextAlignment.Center;
        var identity = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        memberName.VerticalOptions = LayoutOptions.Center;
        identity.Add(avatarRing, 0);
        membershipBadge.Content = membershipLabel;
        ShowMembership(hasActivePlusMembership: false);
        identity.Add(new VerticalStackLayout
        {
            Spacing = 4, VerticalOptions = LayoutOptions.Center, Children = { memberName, membershipBadge }
        }, 1);
        Body.Add(Card(WorkoutIcon.Header(identity, WorkoutIcon.Create("✎", "Edit member information", () =>
        {
            memberEditor.IsVisible = !memberEditor.IsVisible;
            return Task.CompletedTask;
        }),
            WorkoutIcon.Create("↻", "Reload profile", LoadAsync))));
        Body.Add(memberEditor);
        Body.Add(Card(ExerciseSection.Band("Training progress", "↗", progress: true),
            api.HasActivePlusMembership
                ? MemberNavigationTile.Create("★", "Personal records", () => Navigation.PushAsync(new PersonalRecordsPage(api)))
                : RepPathPlusPage.LockedButton(Navigation, "personal records", "Personal records · Plus")));
        Body.Add(Card(Heading("Member preferences"),
            IconRow(
                ("☷", "Fitness and diet", OpenPreferencesAsync),
                ("＋", "Allergies and injuries", () => Navigation.PushAsync(new PlanningIntakePage(api))),
                ("⌖", "Nearby gyms", () => Navigation.PushAsync(new NearbyGymsPage(api))))));
        Body.Add(MemberNavigationTile.Create("↔", "Connected workouts", () => Navigation.PushAsync(new ConnectedWorkoutsPage(api))));
        Body.Add(Card(Heading("Coaching and nutrition"),
            IconRow(
                ("◎", "Trainers", () => Navigation.PushAsync(new TrainerDirectoryPage(api))),
                ("▤", "Nutrition", () => Navigation.PushAsync(new MemberNutritionPage(api))))));
        var signOut = TextAction("Sign out", async () =>
        {
            if (await api.HasPendingOfflineWorkAsync() &&
                !await DisplayAlertAsync("Unsynced workout changes",
                    "You have queued offline workout changes on this device. Signing out will remove local offline data.",
                    "Sign out and remove", "Cancel"))
                return;
            await api.ClearLocalOfflineDataAsync();
            MainPage.ClearMemberSession();
            var window = Window;
            await Navigation.PopModalAsync(animated: false);
            if (window is not null) window.Page = new MainPage();
        });
        var danger = Color.FromArgb("#EF4444");
        signOut.BorderColor = danger;
        signOut.BorderWidth = 1;
        signOut.CornerRadius = 16;
        signOut.BackgroundColor = Color.FromArgb("#21161B");
        signOut.TextColor = danger;
        Body.Add(signOut);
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

    private void ShowMembership(bool hasActivePlusMembership)
    {
        membershipLabel.Text = hasActivePlusMembership ? "Plus" : "Free";
        membershipLabel.TextColor = hasActivePlusMembership ? KineticLogPage.Lime : KineticLogPage.Ink;
        membershipBadge.BackgroundColor = Color.FromArgb(hasActivePlusMembership ? "#273720" : "#242D3A");
        membershipBadge.Stroke = new SolidColorBrush(Color.FromArgb(hasActivePlusMembership ? "#607E32" : "#465367"));
        SemanticProperties.SetDescription(membershipLabel, hasActivePlusMembership ? "RepPath Plus membership" : "Free membership");
    }

    private void ShowAvatar(string? imageUrl)
    {
        var photo = MemberPhotoPicker.PhotoSource(imageUrl);
        avatar.Source = photo;
        avatar.IsVisible = photo is not null;
        initials.IsVisible = photo is null;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!loaded)
            await LoadAsync();
        else
            await RefreshWeightUnitAsync();
    }

    private async Task RefreshWeightUnitAsync()
    {
        var latest = await api.ReadSettingsAsync();
        if (latest.UsePounds != memberSettings.UsePounds && decimal.TryParse(weight.Text, out var current))
            weight.Text = latest.DisplayWeight(memberSettings.WeightInKg(current)).ToString();
        memberSettings = latest;
        weight.Placeholder = $"Weight ({memberSettings.WeightUnit})";
        SemanticProperties.SetDescription(weight, weight.Placeholder);
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        Results.Children.Clear();
        try
        {
            await RefreshWeightUnitAsync();
            profile = await api.GetAsync<UserProfileResponse>("api/profiles/me");
            memberName.Text = $"{profile.FirstName} {profile.LastName}".Trim();
            initials.Text = $"{profile.FirstName.FirstOrDefault()}{profile.LastName.FirstOrDefault()}".Replace("\0", "").ToUpperInvariant();
            first.Text = profile.FirstName;
            last.Text = profile.LastName;
            birth.Date = profile.DateOfBirth?.ToDateTime(TimeOnly.MinValue);
            country.Text = profile.CountryCode;
            height.Text = profile.HeightCm?.ToString();
            weight.Text = profile.WeightKg is decimal kg ? memberSettings.DisplayWeight(kg).ToString() : null;
            image.Value = profile.ImageUrl;
            ShowAvatar(profile.ImageUrl);
            api.HasActivePlusMembership = profile.HasActivePlusMembership;
            ShowMembership(profile.HasActivePlusMembership);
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
            countryCode.Length != 2)
        {
            Results.Add(Text("Enter your name and two-letter country code."));
            return;
        }
        if (!TryReadMeasurement(height.Text, out var cm) || !TryReadMeasurement(weight.Text, out var displayedWeight))
        {
            Results.Add(Text("Enter numeric values for height and weight, or leave them blank."));
            return;
        }
        var input = new CreateUserProfileRequest
        {
            FirstName = first.Text.Trim(), LastName = last.Text.Trim(), CountryCode = countryCode,
            DateOfBirth = birth.Date is DateTime date ? DateOnly.FromDateTime(date) : null,
            HeightCm = cm, WeightKg = displayedWeight is decimal value ? memberSettings.WeightInKg(value) : null, ImageUrl = image.Value?.Trim()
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

    private static bool TryReadMeasurement(string? text, out decimal? measurement)
    {
        measurement = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (!decimal.TryParse(text, out var value))
            return false;
        measurement = value;
        return true;
    }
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
        var intake = await api.ReadPlanningIntakeAsync();
        allergies.Text = intake.Allergies;
        injuries.Text = intake.Injuries;
        loaded = true;
        save.IsEnabled = true;
    }, "Could not load planning information. Save your member profile first.");

    private Task SaveAsync() => RunAsync(async () =>
    {
        var synced = await api.SavePlanningIntakeAsync(new MemberPlanningIntake(allergies.Text, injuries.Text, null));
        Results.Children.Clear();
        Results.Add(Text(synced ? "Planning information saved." :
            "Planning is paused until your safety information syncs. Try again when connected."));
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
