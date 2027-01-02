using OnkelMato.BlogEngine.Core.Model;

namespace OnkelMato.BlogEngine.Pages.PostAdmin;

public sealed record HeaderImagePickerModel(PostModel Post, IReadOnlyList<PostImageOption> ImageOptions);
