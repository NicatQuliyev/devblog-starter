# Plan: `POST /posts` için Slug Benzersizliği Doğrulaması (Hedef Mimariye Uygun)

> **Durum:** Uygulandı.

## Context

`CLAUDE.md` → Bilinen Borçlar'da kayıtlı olan `POST /posts` içinde slug benzersizliği doğrulanmıyor sorunu incelendi. Kod: `PostsEndpoint.cs` — `// TODO: slug uniqueness validation eksik` yorumuyla işaretli, handler `req.Slug`'ı hiçbir kontrol yapmadan doğrudan kaydediyordu. Ayrıca `AppDbContext.cs`'teki `HasIndex(p => p.Slug)` **unique olmayan** bir index idi — DB seviyesinde de bir kısıt yoktu.

Sonuç: aynı slug'la iki post oluşturulabiliyordu, `GET /posts/{slug}` (`FirstOrDefaultAsync`) sadece ilkini dönüyor — ikinci post kendi URL'i üzerinden asla erişilemez hale geliyordu (sessiz veri gölgelenmesi), yorumlar da yanlış posta bağlanabiliyordu.

Bu planın amacı: hem uygulama katmanında (kullanıcıya anlamlı 409 hatası) hem de DB katmanında (yarış durumuna karşı asıl güvence) slug benzersizliğini garanti altına almak — CLAUDE.md'nin hedef mimarisine (`Endpoint → Service → Repository → AppDbContext`, "AppDbContext doğrudan bir endpoint'e enjekte edilemez") uygun şekilde.

**Kullanıcıyla netleştirildi:** Kapsam yalnızca `POST /posts` ile sınırlı tutuldu. `GET /posts` ve `GET /posts/{slug}` mevcut haliyle (AppDbContext doğrudan enjekte edilerek) bırakıldı — bu, `CommentsEndpoint.cs`'deki mevcut kısmi-migrasyon durumuyla (GET /comments → `ICommentService` üzerinden, POST /posts/{slug}/comments → hâlâ AppDbContext doğrudan) tutarlı bir emsal.

## Mevcut Desen (referans — `Comment*` çifti)

Repository/Service katmanı `src/DevBlog.Api/Repositories/` ve `src/DevBlog.Api/Services/` altında zaten `Comment` için kuruluydu; `Post` için birebir aynı iskelet uygulandı:

- **`ICommentRepository`/`CommentRepository`** (`src/DevBlog.Api/Repositories/`): primary-constructor DI (`CommentRepository(AppDbContext db)`), yalnızca bu katman `AppDbContext`'e dokunuyor. Sayfalı sorgular `(IReadOnlyList<T> Items, int TotalCount)` tuple'ı dönüyor.
- **`ICommentService`/`CommentService`** (`src/DevBlog.Api/Services/`): primary-constructor DI (`CommentService(ICommentRepository commentRepository)`), iş kuralları (sayfalama clamp'i, DTO mapping) burada yaşıyor.
- **DI kaydı** (`Program.cs`, `// 1b. Repositories / Services` bölümü): `AddDbContext` sonrası iki ayrı `AddScoped` satırı.
- **Endpoint injection:** minimal API lambda parametresi olarak servis doğrudan enjekte ediliyor, `[FromServices]` gerekmiyor.

## Yapılan Değişiklikler

### 1. `src/DevBlog.Api/Repositories/IPostRepository.cs` (yeni)

```csharp
using DevBlog.Api.Models;

namespace DevBlog.Api.Repositories;

public interface IPostRepository
{
    Task<bool> SlugExistsAsync(string slug);
    Task AddAsync(Post post);
}
```

### 2. `src/DevBlog.Api/Repositories/PostRepository.cs` (yeni)

```csharp
using DevBlog.Api.Data;
using DevBlog.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Repositories;

public class PostRepository(AppDbContext db) : IPostRepository
{
    public Task<bool> SlugExistsAsync(string slug) =>
        db.Posts.AnyAsync(p => p.Slug == slug);

    public async Task AddAsync(Post post)
    {
        db.Posts.Add(post);
        await db.SaveChangesAsync();
    }
}
```

### 3. `src/DevBlog.Api/Services/IPostService.cs` (yeni)

```csharp
using DevBlog.Api.Endpoints;

namespace DevBlog.Api.Services;

public interface IPostService
{
    Task<(bool Success, CreatePostResponse? Post)> CreatePostAsync(CreatePostRequest request, int authorId);
}
```

### 4. `src/DevBlog.Api/Services/PostService.cs` (yeni)

Uygulama katmanındaki asıl kontrol burada yaşıyor; ayrıca DB unique index'e rağmen oluşabilecek yarış durumunu (iki eşzamanlı istek aynı anda `SlugExistsAsync` kontrolünü geçerse) `DbUpdateException` yakalayarak 500 yerine kontrollü bir "conflict" sonucuna çeviriyor:

```csharp
using DevBlog.Api.Endpoints;
using DevBlog.Api.Models;
using DevBlog.Api.Repositories;
using Microsoft.EntityFrameworkCore;

namespace DevBlog.Api.Services;

public class PostService(IPostRepository postRepository) : IPostService
{
    public async Task<(bool Success, CreatePostResponse? Post)> CreatePostAsync(CreatePostRequest request, int authorId)
    {
        if (await postRepository.SlugExistsAsync(request.Slug))
        {
            return (false, null);
        }

        var post = new Post
        {
            Title = request.Title,
            Content = request.Content,
            Slug = request.Slug,
            Tags = request.Tags,
            PublishedAt = DateTime.UtcNow,
            AuthorId = authorId
        };

        try
        {
            await postRepository.AddAsync(post);
        }
        catch (DbUpdateException)
        {
            return (false, null);
        }

        return (true, new CreatePostResponse(post.Id, post.Slug));
    }
}
```

### 5. `src/DevBlog.Api/Endpoints/PostsEndpoint.cs` — yalnızca `POST /posts` handler'ı değişti

`GET /posts` ve `GET /posts/{slug}` **dokunulmadan** kaldı. `POST /posts` handler'ı ve `CreatePostRequest`'in altına yeni bir `CreatePostResponse` eklendi (Naming Convention: Response DTO'ları `Response` ile bitmeli — mevcut anonim `new { post.Id, post.Slug }` yerine):

```csharp
app.MapPost("/posts", async (CreatePostRequest req, IPostService postService, ClaimsPrincipal user) =>
{
    var authorId = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    var (success, post) = await postService.CreatePostAsync(req, authorId);

    return success
        ? Results.Created($"/posts/{post!.Slug}", post)
        : Results.Conflict(new { message = $"'{req.Slug}' slug'ına sahip bir yazı zaten mevcut." });
}).RequireAuthorization();
```

```csharp
public record CreatePostRequest(string Title, string Content, string Slug, string Tags);
public record CreatePostResponse(int Id, string Slug);
```

### 6. DB seviyesinde unique index — `src/DevBlog.Api/Data/AppDbContext.cs`

```csharp
modelBuilder.Entity<Post>()
    .HasIndex(p => p.Slug)
    .IsUnique();
```

Ardından migration: `dotnet ef migrations add AddUniqueSlugIndex --project src/DevBlog.Api/DevBlog.Api.csproj` — `20260720115935_AddPublishedAtIndex` ile aynı desende (`IX_Posts_Slug`'ı drop edip `unique: true` ile yeniden oluşturan), tek amaçlı, dar kapsamlı bir migration üretti. Seed verisindeki 3 post'un slug'ları zaten birbirinden farklı olduğundan (`getting-started-dotnet-minimal-apis`, `ef-core-sqlite-guide`, `angular-standalone-components`), mevcut veriyle çakışma riski yoktu.

Bu adım olmadan yalnızca uygulama katmanındaki kontrol (adım 4), eşzamanlı iki isteğin ikisinin de `SlugExistsAsync` kontrolünü "boş" olarak geçip aynı slug'la iki post kaydetmesine karşı korumasız kalır — DB unique index asıl güvence, adım 4'teki `DbUpdateException` yakalama ise bu nadir durumda kullanıcıya 500 yerine düzgün bir 409 döndürmek için var.

### 7. `Program.cs` DI kaydı

`// 1b. Repositories / Services` bloğuna, mevcut Comment satırlarının hemen altına eklendi:

```csharp
builder.Services.AddScoped<IPostRepository, PostRepository>();
builder.Services.AddScoped<IPostService, PostService>();
```

## Kapsam Dışı

- `GET /posts` ve `GET /posts/{slug}` handler'ları Service/Repository katmanına taşınmadı (kullanıcıyla netleştirildi).
- `AuthEndpoint.cs`, input validation filtreleri, rate limiting, global exception handler gibi diğer bilinen borçlara dokunulmadı.
- Slug karşılaştırması mevcut `GET /posts/{slug}` davranışıyla tutarlı olacak şekilde case-sensitive bırakıldı (SQLite varsayılan `=` karşılaştırması); case-insensitive normalizasyon ayrı bir karar gerektirir, kapsam dışı.

## Doğrulama

1. `AppDbContext.cs` değişikliğinden sonra migration oluştur ve uygula: `dotnet ef migrations add AddUniqueSlugIndex --project src/DevBlog.Api/DevBlog.Api.csproj` ardından `dotnet ef database update --project src/DevBlog.Api/DevBlog.Api.csproj` (ya da `dotnet run` ile otomatik uygulanmasını bekle).
2. Backend'i çalıştır: `dotnet run --project src/DevBlog.Api/DevBlog.Api.csproj`.
3. `POST /auth/login` ile admin token al, ardından `POST /posts` ile bir slug kullanarak post oluştur → `201 Created` ve `CreatePostResponse` (`id`, `slug`) dönmeli.
4. Aynı slug'la tekrar `POST /posts` çağır → `409 Conflict` ve anlamlı bir mesaj dönmeli, veritabanında ikinci bir kayıt oluşmamalı.
5. `GET /posts/{slug}` ile ilk oluşturulan postun hâlâ erişilebilir olduğunu doğrula (regresyon kontrolü).
6. `dotnet build DevBlog.slnx` ile projenin sorunsuz derlendiğini doğrula.
