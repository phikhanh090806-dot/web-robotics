using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using web_robotics.Data;
using web_robotics.Models;
using web_robotics.Services;

namespace web_robotics.Controllers;

[Authorize(Roles = AdminAccount.ContentRoles)]
[Route("quan-tri-noi-bo")]
public class AdminController(RoboticsDbContext db, ILogger<AdminController> logger, IWebHostEnvironment environment,
    ReviewListUpdates reviewUpdates) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? tab = null, string? q = null,
        string? category = null, int page = 1, int? edit = null)
    {
        var cancellation = HttpContext.RequestAborted;
        var query = q?.Trim() ?? "";
        category = category?.Trim() ?? "";
        if (string.IsNullOrEmpty(tab))
            tab = AdminAccess.Modules.FirstOrDefault(module => User.Allows(module.Key, ContentAccess.Read)).Key;
        if (string.IsNullOrEmpty(tab) && User.IsInRole(AdminAccount.User))
            return RedirectToAction("UserHome", "Account");
        if (string.IsNullOrEmpty(tab) || !AdminAccess.Modules.Any(module => module.Key == tab)
            || !(tab == "articles" && edit == 0
                ? User.CanWriteArticle()
                : User.Allows(tab, edit.HasValue ? ContentAccess.Edit : ContentAccess.Read)))
            return Forbid();

        object? editor = null;
        if (edit == 0)
        {
            editor = tab switch
            {
                "articles" => new KnowledgeArticle { ReadTimeMinutes = 5, PublishedDate = DateTime.Today.ToString("dd/MM/yyyy") },
                "publications" => new ResearchPublication { Year = DateTime.Today.Year },
                "documents" => new LabDocGuide { Version = "v1.0" },
                _ => new ProjectItem { Year = DateTime.Today.Year, Status = "Đang nghiên cứu" }
            };
        }
        else if (edit.HasValue)
        {
            editor = tab switch
            {
                "articles" => await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == edit, cancellation),
                "publications" => await db.Publications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == edit, cancellation),
                "documents" => await db.Documents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == edit, cancellation),
                _ => await db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == edit, cancellation)
            };
            if (editor == null)
                TempData["Error"] = "Nội dung này không còn tồn tại.";
        }

        if (editor is ProjectItem { Id: > 0 } liveProject)
        {
            var draftId = await db.ProjectDrafts.Where(x => x.ProjectId == liveProject.Id)
                .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(cancellation);
            if (draftId.HasValue) return RedirectToAction(nameof(ReviewProject), new { id = draftId.Value });
        }
        if (editor != null)
        {
            return View(new AdminIndexModel
            {
                Tab = tab, Query = query, Category = category, Page = Math.Max(1, page), Editor = editor,
                DraftId = editor is ProjectItem ? Guid.NewGuid() : Guid.Empty
            });
        }

        IQueryable<AdminRow> source = tab switch
        {
            "articles" => db.Articles.AsNoTracking().Select(x => new AdminRow { Id = x.Id, Title = x.Title, Category = x.Category, Detail = x.Level, Slug = x.Slug, Year = null }),
            "publications" => db.Publications.AsNoTracking().Select(x => new AdminRow { Id = x.Id, Title = x.Title, Category = x.Category, Detail = x.Authors, Year = x.Year }),
            "documents" => db.Documents.AsNoTracking().Select(x => new AdminRow { Id = x.Id, Title = x.Title, Category = x.Category, Detail = x.Version, Year = null }),
            _ => db.Projects.AsNoTracking().Select(x => new AdminRow { Id = x.Id, Title = x.Title, Category = x.Category, Detail = x.Status, Year = x.Year })
        };

        var categories = await source.Select(x => x.Category).Where(x => x != "").Distinct()
            .OrderBy(x => x).ToListAsync(cancellation);
        if (category.Length > 0)
            source = source.Where(x => x.Category == category);
        if (query.Length > 0)
        {
            var search = query.ToLowerInvariant();
            source = source.Where(x => x.Title.Contains(query) || x.Detail.Contains(query)
                || x.Title.ToLower().Contains(search) || x.Detail.ToLower().Contains(search));
        }

        var total = await source.CountAsync(cancellation);
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)AdminIndexModel.PageSize)));
        var sorted = tab == "publications" ? source.OrderByDescending(x => x.Year).ThenByDescending(x => x.Id)
            : source.OrderByDescending(x => x.Id);

        var model = new AdminIndexModel
        {
            Tab = tab, Query = query, Category = category, Page = page, Total = total,
            Categories = categories,
            Rows = await sorted.Skip((page - 1) * AdminIndexModel.PageSize).Take(AdminIndexModel.PageSize)
                .ToListAsync(cancellation)
        };

        return View(model);
    }

    private IActionResult BackToList(string tab) =>
        RedirectToAction(nameof(Index), new
        {
            tab, q = Request.Form["q"].ToString(), category = Request.Form["filterCategory"].ToString(),
            page = Request.Form["page"].ToString()
        });

    private IActionResult EditorError(string tab, object editor, string message)
    {
        TempData["Error"] = message;
        return View(nameof(Index), new AdminIndexModel
        {
            Tab = tab, Editor = editor,
            DraftId = Guid.TryParse(Request.Form["draftId"], out var draftId) ? draftId : Guid.Empty,
            DraftRevision = int.TryParse(Request.Form["draftRevision"], out var revision) ? revision : 0,
            Query = Request.Form["q"].ToString(),
            Category = Request.Form["filterCategory"].ToString(),
            Page = int.TryParse(Request.Form["page"], out var page) ? Math.Max(1, page) : 1
        });
    }

    private IActionResult SaveEditor(string tab, object editor, Action? onFailure = null)
    {
        try
        {
            db.SaveChanges();
            if (tab == "articles") reviewUpdates.ArticlesChanged();
            if (editor is KnowledgeArticle { ReviewStatus: ArticleReviewStatus.Pending })
                return RedirectToAction("UserHome", "Account");
            return BackToList(tab);
        }
        catch (DbUpdateException exception)
        {
            logger.LogWarning("Could not save admin content in {Tab}: {ErrorType}", tab, exception.GetType().Name);
            onFailure?.Invoke();
            TempData.Remove("Success");
            return EditorError(tab, editor, "Không thể lưu nội dung. Hãy kiểm tra dữ liệu và thử lại.");
        }
    }

    private IActionResult DeleteItem(string tab, object? item, string? title)
    {
        if (item == null)
        {
            TempData["Error"] = "Nội dung này không còn tồn tại.";
            return BackToList(tab);
        }

        try
        {
            db.Remove(item);
            db.SaveChanges();
            if (tab == "articles") reviewUpdates.ArticlesChanged();
            if (tab == "projects") reviewUpdates.ProjectsChanged();
            TempData["Success"] = $"Đã xóa \"{title}\".";
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = "Nội dung này đã được xóa.";
        }
        catch (DbUpdateException exception)
        {
            logger.LogWarning("Could not delete admin content in {Tab}: {ErrorType}", tab, exception.GetType().Name);
            TempData["Error"] = "Không thể xóa nội dung. Hãy thử lại.";
        }

        return BackToList(tab);
    }

    [HttpGet("du-an/cho-duyet")]
    [RequireContentAccess("projects", ContentAccess.Edit)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ProjectReviews(int page = 1, string? q = null, string? category = null, bool fragment = false)
    {
        q = q?.Trim() ?? "";
        category = category is "new" or "update" ? category : "";
        var drafts = db.ProjectDrafts.AsNoTracking();
        if (q.Length > 0)
        {
            var search = q.ToLowerInvariant();
            drafts = drafts.Where(x => x.Title.ToLower().Contains(search));
        }
        if (category == "new") drafts = drafts.Where(x => x.ProjectId == null);
        if (category == "update") drafts = drafts.Where(x => x.ProjectId != null);

        var count = await drafts.CountAsync();
        var pages = Math.Max(1, (int)Math.Ceiling(count / (double)AdminIndexModel.PageSize));
        page = Math.Clamp(page, 1, pages);
        var rows = await drafts.OrderByDescending(x => x.UpdatedUtc).ThenBy(x => x.Id)
            .Skip((page - 1) * AdminIndexModel.PageSize).Take(AdminIndexModel.PageSize)
            .Select(x => new ProjectReviewRow(x.Id, x.Title, x.ProjectId != null, x.Revision)).ToListAsync();
        var model = new ProjectReviewList(rows, page, pages, count, q, category);
        return fragment ? PartialView("_ProjectReviewRows", model) : View(model);
    }

    [HttpGet("du-an/cho-duyet/updates")]
    [RequireContentAccess("projects", ContentAccess.Edit)]
    public Task ProjectReviewUpdates() => StreamReviewUpdates(reviewUpdates.WatchProjects);

    [HttpGet("bai-viet/cho-duyet/updates")]
    [Authorize(Roles = AdminAccount.Administrator)]
    public Task ArticleReviewUpdates() => StreamReviewUpdates(reviewUpdates.WatchArticles);

    private async Task StreamReviewUpdates(Func<Task> watch)
    {
        var cancellation = HttpContext.RequestAborted;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpResponseBodyFeature>()?.DisableBuffering();
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var next = watch();
                await Response.WriteAsync("data: refresh\n\n", cancellation);
                await Response.Body.FlushAsync(cancellation);
                await Task.WhenAny(next, Task.Delay(TimeSpan.FromSeconds(30), cancellation));
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // The browser closed the stream.
        }
    }

    [HttpGet("du-an/cho-duyet/{id:guid}")]
    [RequireContentAccess("projects", ContentAccess.Edit)]
    public async Task<IActionResult> ReviewProject(Guid id, string? q = null, string? category = null, int page = 1)
    {
        var draft = await db.ProjectDrafts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        return draft == null ? NotFound() : View(nameof(Index), new AdminIndexModel
        {
            Tab = "projects", Editor = draft.ReadContent(), DraftId = id, DraftRevision = draft.Revision,
            Query = q ?? "", Category = category ?? "", Page = Math.Max(1, page)
        });
    }

    [HttpPost("SaveProject")]
    [RequireContentAccess("projects", ContentAccess.Edit)]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> SaveProject(ProjectItem model, string? keyFeaturesText, IFormFile? imageFile,
        Guid draftId, int draftRevision, bool publish = false)
    {
        if (publish && !User.Allows("projects", ContentAccess.Manage)) return Forbid();
        if (draftId == Guid.Empty || draftRevision < 0 || (publish && draftRevision == 0)) return BadRequest();
        var draft = await db.ProjectDrafts.FindAsync(draftId);
        if ((draft?.Revision ?? 0) != draftRevision || (draft != null && (draft.ProjectId ?? 0) != model.Id))
            return DraftConflict();
        if (draft == null && model.Id != 0 && await db.ProjectDrafts.AnyAsync(x => x.ProjectId == model.Id))
            return DraftConflict();
        model.KeyFeatures = SplitLines(keyFeaturesText);
        model.Category ??= string.Empty;
        model.Status ??= string.Empty;
        model.ShortDescription ??= string.Empty;
        model.DetailedDescription ??= string.Empty;
        model.TechStack ??= string.Empty;
        model.Specifications ??= string.Empty;
        model.LeadResearcher ??= string.Empty;
        model.ImageUrl ??= string.Empty;
        model.ImageCaption ??= string.Empty;
        if (ModelState[nameof(model.Id)]?.Errors.Count > 0 || model.Id < 0)
            return BadRequest();

        if (string.IsNullOrWhiteSpace(model.Title))
        {
            return EditorError("projects", model, "Tên dự án không được để trống.");
        }

        if (string.IsNullOrWhiteSpace(model.Category) || string.IsNullOrWhiteSpace(model.LeadResearcher) ||
            string.IsNullOrWhiteSpace(model.TechStack))
        {
            return EditorError("projects", model, "Hãy điền lĩnh vực, chủ nhiệm đề tài và công nghệ sử dụng.");
        }

        if (ModelState[nameof(model.Year)]?.Errors.Count > 0)
            return EditorError("projects", model, "Hãy nhập giá trị số hợp lệ.");

        model.Title = model.Title.Trim();
        model.Category = model.Category.Trim();
        model.LeadResearcher = model.LeadResearcher.Trim();
        model.TechStack = model.TechStack.Trim();

        model.Slug = string.IsNullOrWhiteSpace(model.Slug) ? Slugify(model.Title) : model.Slug.Trim().ToLowerInvariant();
        model.IsCompletedProduct = model.Status == "Đã hoàn thành";
        if (string.IsNullOrWhiteSpace(model.ImageUrl))
        {
            model.ImageUrl = "https://images.unsplash.com/photo-1485827404703-89b55fcc595e?auto=format&fit=crop&w=800&q=80";
        }

        if (model.Slug.Length == 0)
            return EditorError("projects", model, "Hãy nhập slug có ít nhất một chữ cái hoặc chữ số.");
        if (model.Id != 0 && db.Projects.Any(x => x.Slug == model.Slug && x.Id != model.Id))
            return EditorError("projects", model, "Slug đã được sử dụng. Hãy nhập slug khác.");

        var existing = model.Id == 0 ? null : await db.Projects.FindAsync(model.Id);
        if (model.Id != 0 && existing == null)
            return EditorError("projects", model, "Không tìm thấy dự án cần cập nhật.");

        if (model.Id == 0 && await db.Projects.AnyAsync(x => x.Slug == model.Slug))
        {
            if (draft != null) return EditorError("projects", model, "Slug đã được sử dụng. Hãy nhập slug khác.");
            model.Slug = $"{model.Slug}-{Guid.NewGuid().ToString("N")[..8]}";
        }

        string? uploadedPath = null;
        var previousUrl = model.ImageUrl;
        if (imageFile != null)
        {
            if (imageFile.Length is < 12 or > 5 * 1024 * 1024)
                return EditorError("projects", model, "Chọn tệp hợp lệ có dung lượng tối đa 5 MB.");

            try
            {
                await using var input = imageFile.OpenReadStream();
                var header = new byte[12];
                var cancellation = HttpContext.RequestAborted;
                await input.ReadExactlyAsync(header, cancellation);
                var extension = GetUploadExtension(header, input);
                if (extension == null)
                    return EditorError("projects", model, "Chọn tệp JPG, PNG, WebP, PDF hoặc DOCX.");

                var directory = Path.Combine(environment.WebRootPath, "uploads", "projects");
                Directory.CreateDirectory(directory);
                var fileName = $"{Guid.NewGuid():N}{extension}";
                uploadedPath = Path.Combine(directory, fileName);
                await using var output = new FileStream(uploadedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await output.WriteAsync(header, cancellation);
                await input.CopyToAsync(output, cancellation);
                model.ImageUrl = $"/uploads/projects/{fileName}";
            }
            catch (OperationCanceledException)
            {
                DeleteIncompleteImage(uploadedPath);
                throw;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                DeleteIncompleteImage(uploadedPath);
                logger.LogWarning("Could not write an uploaded project image: {ErrorType}", exception.GetType().Name);
                return EditorError("projects", model, "Không thể tải tệp lên. Hãy chọn lại tệp và thử lại.");
            }
        }

        if (publish)
        {
            if (existing == null) db.Projects.Add(model);
            else db.Entry(existing).CurrentValues.SetValues(model);
            db.ProjectDrafts.Remove(draft!);
        }
        else
        {
            if (draft == null)
            {
                draft = new ProjectDraft { Id = draftId, ProjectId = existing?.Id };
                db.ProjectDrafts.Add(draft);
            }
            draft.SaveContent(model);
        }
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            DeleteIncompleteImage(uploadedPath);
            return DraftConflict();
        }
        catch (DbUpdateException exception)
        {
            DeleteIncompleteImage(uploadedPath);
            model.ImageUrl = previousUrl;
            logger.LogWarning("Could not save project draft {Id}: {ErrorType}", draftId, exception.GetType().Name);
            return EditorError("projects", model, "Không thể lưu. Kiểm tra slug và mở lại bản nháp mới nhất trước khi thử lại.");
        }
        reviewUpdates.ProjectsChanged();
        TempData["Success"] = publish ? $"Đã xuất bản “{model.Title}”." : "Đã lưu bản nháp. Bạn có thể tiếp tục chỉnh sửa và xem trước.";
        var reviewFilters = new
        {
            q = Request.Form["q"].ToString(),
            category = Request.Form["filterCategory"].ToString(),
            page = Request.Form["page"].ToString()
        };
        return publish
            ? RedirectToAction(nameof(ProjectReviews), reviewFilters)
            : RedirectToAction(nameof(ReviewProject), new { id = draftId, reviewFilters.q, reviewFilters.category, reviewFilters.page });
    }

    private IActionResult DraftConflict()
    {
        TempData["Error"] = "Bản nháp đã thay đổi hoặc đã được xuất bản. Hãy mở lại phiên bản mới nhất.";
        return RedirectToAction(nameof(ProjectReviews));
    }

    private static string? GetUploadExtension(ReadOnlySpan<byte> header, Stream input)
    {
        if (header.StartsWith(new byte[] { 0xff, 0xd8, 0xff })) return ".jpg";
        if (header.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a })) return ".png";
        if (header.StartsWith("RIFF"u8) && header[8..].SequenceEqual("WEBP"u8)) return ".webp";
        if (header.StartsWith("%PDF-"u8)) return ".pdf";
        if (header.StartsWith(new byte[] { 0x50, 0x4b, 0x03, 0x04 }))
        {
            try
            {
                input.Position = 0;
                using var archive = new System.IO.Compression.ZipArchive(input, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
                if (archive.GetEntry("[Content_Types].xml") != null &&
                    archive.GetEntry("word/document.xml") != null &&
                    archive.GetEntry("word/vbaProject.bin") == null)
                    return ".docx";
            }
            catch (InvalidDataException)
            {
                return null;
            }
            finally
            {
                input.Position = header.Length;
            }
        }

        return null;
    }

    private void DeleteIncompleteImage(string? path)
    {
        if (path == null) return;
        try
        {
            System.IO.File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not remove an incomplete project image: {ErrorType}", exception.GetType().Name);
        }
    }

    [HttpPost("DeleteProject")]
    [RequireContentAccess("projects", ContentAccess.Manage)]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteProject(int id)
    {
        var item = db.Projects.Find(id);
        return DeleteItem("projects", item, item?.Title);
    }

    [HttpPost("SaveArticle")]
    [ValidateAntiForgeryToken]
    public IActionResult SaveArticle(KnowledgeArticle model, string? tagsText)
    {
        if (!(model.Id == 0 ? User.CanWriteArticle() : User.Allows("articles", ContentAccess.Edit)))
            return Forbid();

        model.Tags = SplitComma(tagsText);
        model.Category ??= string.Empty;
        model.Level ??= string.Empty;
        model.Author ??= string.Empty;
        model.PublishedDate ??= string.Empty;
        model.Summary ??= string.Empty;
        model.ContentMarkdown ??= string.Empty;
        if (ModelState[nameof(model.Id)]?.Errors.Count > 0 || model.Id < 0)
            return BadRequest();
        var submittedByUser = User.IsInRole(AdminAccount.User);
        if (submittedByUser && string.IsNullOrWhiteSpace(model.ContentMarkdown))
            return EditorError("articles", model, "Hãy nhập nội dung bài viết trước khi gửi duyệt.");

        if (string.IsNullOrWhiteSpace(model.Title))
        {
            return EditorError("articles", model, "Tiêu đề bài viết không được để trống.");
        }

        if (ModelState[nameof(model.ReadTimeMinutes)]?.Errors.Count > 0)
            return EditorError("articles", model, "Hãy nhập giá trị số hợp lệ.");

        model.Title = model.Title.Trim();

        model.Slug = string.IsNullOrWhiteSpace(model.Slug) ? Slugify(model.Title) : model.Slug.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(model.PublishedDate))
        {
            model.PublishedDate = DateTime.Now.ToString("dd/MM/yyyy");
        }
        if (model.ReadTimeMinutes <= 0) model.ReadTimeMinutes = 5;

        if (model.Slug.Length == 0)
            return EditorError("articles", model, "Hãy nhập slug có ít nhất một chữ cái hoặc chữ số.");
        var allArticles = db.Articles.IgnoreQueryFilters();
        if (model.Id != 0 && allArticles.Any(x => x.Slug == model.Slug && x.Id != model.Id))
            return EditorError("articles", model, "Slug đã được sử dụng. Hãy nhập slug khác.");

        if (model.Id == 0)
        {
            if (allArticles.Any(x => x.Slug == model.Slug))
            {
                model.Slug = $"{model.Slug}-{Guid.NewGuid().ToString("N")[..8]}";
            }
            model.ReviewStatus = ArticleReviewStatus.Published;
            model.SubmittedById = null;
            if (submittedByUser)
            {
                if (!int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId))
                    return Forbid();
                model.ReviewStatus = ArticleReviewStatus.Pending;
                model.SubmittedById = userId;
                model.PublishedDate = string.Empty;
            }

            db.Articles.Add(model);
            TempData["Success"] = submittedByUser
                ? $"Đã gửi bài viết \"{model.Title}\" để Admin kiểm duyệt."
                : $"Đã thêm bài viết \"{model.Title}\".";
        }
        else
        {
            var existing = db.Articles.FirstOrDefault(x => x.Id == model.Id);
            if (existing == null)
            {
                return EditorError("articles", model, "Không tìm thấy bài viết cần cập nhật.");
            }

            existing.Title = model.Title;
            existing.Slug = model.Slug;
            existing.Category = model.Category;
            existing.Level = model.Level;
            existing.Author = model.Author;
            existing.PublishedDate = model.PublishedDate;
            existing.ReadTimeMinutes = model.ReadTimeMinutes;
            existing.Summary = model.Summary;
            existing.ContentMarkdown = model.ContentMarkdown;
            existing.Tags = model.Tags;
            TempData["Success"] = $"Đã cập nhật bài viết \"{model.Title}\".";
        }

        return SaveEditor("articles", model);
    }

    [Authorize(Roles = AdminAccount.Administrator)]
    [HttpGet("bai-viet/cho-duyet")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ArticleReviews(int page = 1, bool fragment = false)
    {
        var cancellation = HttpContext.RequestAborted;
        var pending = db.Articles.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.ReviewStatus == ArticleReviewStatus.Pending);
        var total = await pending.CountAsync(cancellation);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)AdminIndexModel.PageSize));
        page = Math.Clamp(page, 1, pages);
        var rows = await pending.OrderByDescending(x => x.Id)
            .Skip((page - 1) * AdminIndexModel.PageSize).Take(AdminIndexModel.PageSize)
            .Select(x => new ArticleReviewRow(x.Id, x.Title, x.Author, x.Category, x.Slug, x.ReviewStatus))
            .ToListAsync(cancellation);
        var model = new ArticleReviewList(rows, page, pages, total);
        return fragment ? PartialView("_ArticleReviewRows", model) : View(model);
    }

    [Authorize(Roles = AdminAccount.Administrator)]
    [HttpGet("bai-viet/cho-duyet/{id:int}")]
    public async Task<IActionResult> ReviewArticle(int id)
    {
        var article = await db.Articles.IgnoreQueryFilters().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && x.ReviewStatus == ArticleReviewStatus.Pending, HttpContext.RequestAborted);
        return article == null ? NotFound() : View(article);
    }

    [Authorize(Roles = AdminAccount.Administrator)]
    [HttpPost("bai-viet/cho-duyet/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DecideArticleReview(int id, bool? approve)
    {
        if (approve == null) return BadRequest();

        var status = approve.Value ? ArticleReviewStatus.Published : ArticleReviewStatus.Rejected;
        var date = approve.Value ? DateTime.Today.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) : "";
        var changed = await db.Articles.IgnoreQueryFilters()
            .Where(x => x.Id == id && x.ReviewStatus == ArticleReviewStatus.Pending)
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.ReviewStatus, status)
                .SetProperty(x => x.PublishedDate, date), HttpContext.RequestAborted);

        if (changed == 0)
            TempData["Error"] = "Bài viết này đã được xử lý hoặc không còn tồn tại.";
        else
        {
            reviewUpdates.ArticlesChanged();
            TempData["Success"] = approve.Value ? "Đã duyệt và xuất bản bài viết." : "Đã từ chối bài viết.";
        }

        return RedirectToAction(nameof(ArticleReviews));
    }

    [HttpPost("DeleteArticle")]
    [RequireContentAccess("articles", ContentAccess.Manage)]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteArticle(int id)
    {
        var item = db.Articles.FirstOrDefault(x => x.Id == id);
        return DeleteItem("articles", item, item?.Title);
    }

    [HttpPost("SavePublication")]
    [RequireContentAccess("publications", ContentAccess.Edit)]
    [ValidateAntiForgeryToken]
    public IActionResult SavePublication(ResearchPublication model)
    {
        model.Authors ??= string.Empty;
        model.JournalOrConference ??= string.Empty;
        model.Doi ??= string.Empty;
        model.Abstract ??= string.Empty;
        model.PaperUrl ??= string.Empty;
        model.CitationRank ??= string.Empty;
        model.Category ??= string.Empty;
        if (ModelState[nameof(model.Id)]?.Errors.Count > 0 || model.Id < 0)
            return BadRequest();

        if (string.IsNullOrWhiteSpace(model.Title))
        {
            return EditorError("publications", model, "Tiêu đề công bố không được để trống.");
        }

        if (ModelState[nameof(model.Year)]?.Errors.Count > 0)
            return EditorError("publications", model, "Hãy nhập giá trị số hợp lệ.");

        model.Title = model.Title.Trim();

        if (model.Year <= 0) model.Year = DateTime.Now.Year;

        if (model.Id == 0)
        {
            db.Publications.Add(model);
            TempData["Success"] = $"Đã thêm công bố \"{model.Title}\".";
        }
        else
        {
            var existing = db.Publications.FirstOrDefault(x => x.Id == model.Id);
            if (existing == null)
            {
                return EditorError("publications", model, "Không tìm thấy công bố cần cập nhật.");
            }

            existing.Title = model.Title;
            existing.Authors = model.Authors;
            existing.JournalOrConference = model.JournalOrConference;
            existing.Year = model.Year;
            existing.Doi = model.Doi;
            existing.Abstract = model.Abstract;
            existing.PaperUrl = model.PaperUrl;
            existing.CitationRank = model.CitationRank;
            existing.Category = model.Category;
            TempData["Success"] = $"Đã cập nhật công bố \"{model.Title}\".";
        }

        return SaveEditor("publications", model);
    }

    [HttpPost("DeletePublication")]
    [RequireContentAccess("publications", ContentAccess.Manage)]
    [ValidateAntiForgeryToken]
    public IActionResult DeletePublication(int id)
    {
        var item = db.Publications.Find(id);
        return DeleteItem("publications", item, item?.Title);
    }

    [HttpPost("SaveDocument")]
    [RequireContentAccess("documents", ContentAccess.Edit)]
    [ValidateAntiForgeryToken]
    public IActionResult SaveDocument(LabDocGuide model)
    {
        model.Category ??= string.Empty;
        model.FileSize ??= string.Empty;
        model.Version ??= string.Empty;
        model.Description ??= string.Empty;
        model.TargetAudience ??= string.Empty;
        model.DownloadOrViewUrl ??= string.Empty;
        if (ModelState[nameof(model.Id)]?.Errors.Count > 0 || model.Id < 0)
            return BadRequest();

        if (string.IsNullOrWhiteSpace(model.Title))
        {
            return EditorError("documents", model, "Tên tài liệu không được để trống.");
        }

        model.Title = model.Title.Trim();

        if (model.Id == 0)
        {
            db.Documents.Add(model);
            TempData["Success"] = $"Đã thêm tài liệu \"{model.Title}\".";
        }
        else
        {
            var existing = db.Documents.FirstOrDefault(x => x.Id == model.Id);
            if (existing == null)
            {
                return EditorError("documents", model, "Không tìm thấy tài liệu cần cập nhật.");
            }

            existing.Title = model.Title;
            existing.Category = model.Category;
            existing.FileSize = model.FileSize;
            existing.Version = model.Version;
            existing.Description = model.Description;
            existing.TargetAudience = model.TargetAudience;
            existing.DownloadOrViewUrl = model.DownloadOrViewUrl;
            TempData["Success"] = $"Đã cập nhật tài liệu \"{model.Title}\".";
        }

        return SaveEditor("documents", model);
    }

    [HttpPost("DeleteDocument")]
    [RequireContentAccess("documents", ContentAccess.Manage)]
    [ValidateAntiForgeryToken]
    public IActionResult DeleteDocument(int id)
    {
        var item = db.Documents.Find(id);
        return DeleteItem("documents", item, item?.Title);
    }

    [HttpPost("tai-anh")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadImages(List<IFormFile> files)
    {
        if (!User.Allows("projects", ContentAccess.Edit) && !User.CanWriteArticle())
            return Forbid();

        if (files == null || files.Count == 0)
            return BadRequest(new { error = "Chưa chọn ảnh nào." });

        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".gif" };
        var uploadDir = Path.Combine(environment.WebRootPath, "uploads", "posts");
        Directory.CreateDirectory(uploadDir);

        var urls = new List<string>();
        foreach (var file in files.Take(20))
        {
            if (file.Length <= 0 || file.Length > 5 * 1024 * 1024) continue;
            var ext = Path.GetExtension(file.FileName);
            if (string.IsNullOrEmpty(ext) || !allowed.Contains(ext)) continue;

            var fileName = $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
            var fullPath = Path.Combine(uploadDir, fileName);
            await using var stream = System.IO.File.Create(fullPath);
            await file.CopyToAsync(stream, HttpContext.RequestAborted);
            urls.Add($"/uploads/posts/{fileName}");
        }

        if (urls.Count == 0)
            return BadRequest(new { error = "Chỉ hỗ trợ ảnh JPG, PNG, WebP, GIF tối đa 5 MB mỗi ảnh." });

        return Json(new { urls });
    }

    [HttpPost("nhap-word")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportWord(IFormFile? file)
    {
        if (!User.Allows("projects", ContentAccess.Edit) && !User.CanWriteArticle())
            return Forbid();

        if (file == null || file.Length <= 0)
            return BadRequest(new { error = "Vui lòng chọn một tệp Word (.docx)." });

        if (file.Length > 15 * 1024 * 1024)
            return BadRequest(new { error = "Tệp Word không được vượt quá 15 MB." });

        if (!string.Equals(Path.GetExtension(file.FileName), ".docx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Chỉ hỗ trợ định dạng tệp Word .docx." });

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await web_robotics.Services.WordImportService.ParseDocxAsync(
                stream, environment.WebRootPath, HttpContext.RequestAborted);
            return Json(result);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể đọc tệp Word .docx");
            return BadRequest(new { error = "Không thể đọc nội dung tệp Word này. Hãy kiểm tra lại định dạng .docx." });
        }
    }

    private static List<string> SplitLines(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? new List<string>()
            : text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static List<string> SplitComma(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? new List<string>()
            : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string Slugify(string input)
    {
        var chars = input.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var raw = new string(chars);
        while (raw.Contains("--")) raw = raw.Replace("--", "-");
        return raw.Trim('-');
    }
}
