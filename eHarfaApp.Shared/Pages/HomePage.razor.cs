using eHarfaApp.Shared.DAL;
using eHarfaApp.Shared.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace eHarfaApp.Shared.Pages;

public partial class HomePage : ComponentBase
{
    [Inject]
    public ISongService SongService { get; set; } = null!;

    [Inject]
    public NavigationManager NavigationManager { get; set; } = null!;

    [Inject]
    public HomeState HomeState { get; set; } = null!;

    private List<SongCategory> Categories { get; set; } = [];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            Categories = await SongService.GetCategoriesFromDatabaseAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private void ShowView(HomeView view)
    {
        HomeState.View = view;
    }

    private void HandleSwipe(SwipeEventArgs e)
    {
        // Finger moving to the left shows the view on the right ("Categorii"),
        // finger moving to the right shows the view on the left ("Toate cântările").
        if (e.SwipeDirection == SwipeDirection.RightToLeft)
            HomeState.View = HomeView.Categories;
        else if (e.SwipeDirection == SwipeDirection.LeftToRight)
            HomeState.View = HomeView.AllSongs;
    }

    private void OpenCategory(string categoryId)
    {
        NavigationManager.NavigateTo(RoutingLinks.GetCategoryPageLink(categoryId));
    }
}
