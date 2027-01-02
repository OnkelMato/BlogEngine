using Microsoft.AspNetCore.Mvc.RazorPages;
using OnkelMato.BlogEngine.Core.Model;
using OnkelMato.BlogEngine.Core.Repository;

namespace OnkelMato.BlogEngine.Pages;

public class TagCloudModel(BlogEngineReadRepository repository) : PageModel
{
    public IReadOnlyList<PostTagUsage> Tags { get; private set; } = [];

    private int _maxPostCount;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Tags = await repository.GetPostTagUsageAsync(cancellationToken);
        _maxPostCount = Tags.Count == 0 ? 1 : Tags.Max(tag => tag.PostCount);
    }

    public double GetTagWeight(int postCount) => (postCount - 1d) / Math.Max(1, _maxPostCount - 1);
}
