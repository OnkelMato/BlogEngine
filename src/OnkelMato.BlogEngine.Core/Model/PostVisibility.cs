namespace OnkelMato.BlogEngine.Core.Model;

public static class PostVisibility
{
    public static bool AppearsInBlogFeed(this ShowState state) =>
        state is ShowState.Blog or ShowState.BlogAndMenu or ShowState.BlogAndFooter;

    public static bool CanReadOnWebsite(this ShowState state, bool allowAdministration) =>
        state != ShowState.None || allowAdministration;
}
