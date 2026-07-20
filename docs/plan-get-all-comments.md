# Plan: GET /comments — Tüm Yorumları Listeleyen Endpoint

## Bağlam

Şu an `CommentsEndpoint.cs` içinde sadece `POST /posts/{slug}/comments` var; hiçbir yerde
tüm yorumları (global olarak, sayfalanmış) dönen bir okuma endpoint'i yok. Tek dolaylı okuma
yolu `GET /posts/{slug}` içine gömülü, o post'a özel yorum listesi.

Bu plan, `CLAUDE.md`'de tanımlanan **hedef mimariyi** izliyor:

```
Endpoint  →  Service (iş mantığı)  →  Repository (veri erişimi)  →  AppDbContext
```

Mevcut `PostsEndpoint`, `CommentsEndpoint`, `AuthEndpoint` handler'larının hepsi `AppDbContext`'i
doğrudan enjekte ediyor — bu bilinen bir mimari borç ve bu plan kapsamında dokunulmuyor
(kullanıcı onayı olmadan kapsam dışı refactor yapılmıyor). Bu plan, repodaki **ilk**
Service/Repository katmanını, yalnızca yeni endpoint için ekliyor.

## Rota Tasarımı

- **Rota:** `GET /comments`
- **Query param'lar:** `page = 1`, `pageSize = 10` (PostsEndpoint'teki `GET /posts` ile aynı
  clamp mantığı: `page = Math.Max(page, 1)`, `pageSize = Math.Clamp(pageSize, 1, 100)`)
- **Sıralama:** `CreatedAt` descending (en yeni yorum önce)
- **Auth:** Yok (anonim) — diğer tüm `GET` endpoint'leri (`/posts`, `/posts/{slug}`) de anonim,
  tutarlılık için bu da anonim kalmalı. Sadece `POST /posts` `.RequireAuthorization()` kullanıyor.

## Checkpoint'ler

- [ ] **1. Repository katmanı** — `src/DevBlog.Api/Repositories/ICommentRepository.cs` ve
      `CommentRepository.cs` (namespace `DevBlog.Api.Repositories`)
  - `Task<(IReadOnlyList<Comment> Items, int TotalCount)> GetAllAsync(int page, int pageSize)`
  - `AppDbContext`'e erişen tek katman: `db.Comments.Include(c => c.Post).OrderByDescending(c => c.CreatedAt)`,
    `CountAsync()`, sonra `Skip/Take`.

- [ ] **2. Service katmanı** — `src/DevBlog.Api/Services/ICommentService.cs` ve
      `CommentService.cs` (namespace `DevBlog.Api.Services`)
  - `Task<GetCommentsResponse> GetAllAsync(int page, int pageSize)`
  - Page/pageSize doğrulama (clamp) burada yaşar, repository'yi çağırır, `Comment` →
    `CommentResponse` mapping'i yapar, `TotalPages` hesaplar.

- [ ] **3. Endpoint** — `src/DevBlog.Api/Endpoints/CommentsEndpoint.cs` güncellenir
  - `app.MapGet("/comments", async (ICommentService commentService, int page = 1, int pageSize = 10) => Results.Ok(await commentService.GetAllAsync(page, pageSize)));`
  - Naming convention'daki "Response" kuralına uyarak (mevcut anonim `new {}` borcunu bu yeni
    kod için tekrarlamadan) iki named record eklenir:
    ```csharp
    public record CommentResponse(int Id, string AuthorName, string Body, DateTime CreatedAt, int PostId, string PostSlug, string PostTitle);
    public record GetCommentsResponse(IEnumerable<CommentResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages);
    ```
  - Alan adları (`Items/Page/PageSize/TotalCount/TotalPages`) frontend'deki `PagedResult<T>`
    (`post.service.ts`) ile tutarlı.

- [ ] **4. DI kaydı** — `src/DevBlog.Api/Program.cs` güncellenir
  ```csharp
  builder.Services.AddScoped<ICommentRepository, CommentRepository>();
  builder.Services.AddScoped<ICommentService, CommentService>();
  ```

- [ ] **5. Doğrulama**
  - `dotnet build DevBlog.slnx` ile derleme
  - `dotnet run --project src/DevBlog.Api/DevBlog.Api.csproj` ile API'yi ayağa kaldırıp
    `GET /comments?page=1&pageSize=10` çağrısıyla seed verisindeki yorumların döndüğünü kontrol etmek
  - (Otomatik test altyapısı yok, bu yüzden manuel doğrulama gerekiyor)

## Kapsam Dışı

- Mevcut `PostsEndpoint`/`CommentsEndpoint`/`AuthEndpoint` handler'larının Service/Repository
  desenine taşınması (bilinen borç, ayrı bir karar gerektirir)
- `postSlug` gibi ek filtreler
- Frontend `PostService`'e karşılık gelen bir `getComments()` metodu eklenmesi
