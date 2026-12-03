using FitnessPlatform.Contracts.Profiles;

namespace FitnessPlatform.Mobile;

internal sealed class GymEquipmentPage : MemberContentPage
{
    private readonly MemberTrainingApi api;
    private bool loaded;

    public GymEquipmentPage(MemberTrainingApi api) : base("Gym equipment")
    {
        this.api = api;
        Body.Add(Action("Reload equipment", LoadAsync));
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
        const string route = "api/member/gyms/equipment";
        var equipment = await api.GetAsync<GymEquipmentResponse>(route);
        Results.Children.Clear();
        if (string.IsNullOrWhiteSpace(equipment.GymName))
        {
            Results.Add(Text("Save a preferred gym first."));
            return;
        }

        Results.Add(Heading(equipment.GymName));
        var choices = new List<(string Name, CheckBox Checkbox)>();
        foreach (var option in equipment.EquipmentOptions.Union(equipment.AvailableEquipment, StringComparer.OrdinalIgnoreCase))
        {
            var check = new CheckBox { IsChecked = equipment.AvailableEquipment.Contains(option, StringComparer.OrdinalIgnoreCase) };
            SemanticProperties.SetDescription(check, option);
            choices.Add((option, check));
            Results.Add(new HorizontalStackLayout { Children = { check, Text(option) } });
        }
        var message = Text("");
        Results.Add(Action("Save equipment checklist", () => RunAsync(async () =>
        {
            var selected = choices.Where(item => item.Checkbox.IsChecked).Select(item => item.Name).ToList();
            if (selected.Count > 60)
            {
                message.Text = "Select up to 60 items.";
                return;
            }
            await api.PutAsync(route, new SaveGymEquipmentRequest(equipment.GymName, selected));
            message.Text = "Equipment checklist saved.";
        }, "Could not save the checklist. Reload the equipment and try again.")));
        Results.Add(message);
        loaded = true;
    }, "Could not load your gym equipment. Try again.");
}
