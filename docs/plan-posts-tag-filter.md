# Plan: `GET /posts?tag={tag}` — Tag'e Göre Post Filtreleme

> **Durum:** Planlandı, henüz uygulanmadı.

## Context

Kullanıcı, `GET /posts` endpoint'ine bir `tag` query parametresi eklenmesini istiyor: verilen tag'e sahip post'ları döndürecek.

**Önemli not (ilişkisiz, ayrı konu):** Az önce tamamlanan slug-uniqueness işinin son doğrulama adımı (`dotnet build` / `dotnet ef migrations add`) şu an dosya kilidi yüzünden başarısız oluyor — `DevBlog.Api.exe` çalışan bir `dotnet run` süreci tarafından kilitli, bu bir kod hatası değil. Bu iş için build/migration adımına geçmeden önce o süreci durdurmak gerekecek; bu planın kapsamı dışında ama verification aşamasında hatırlatılıyor.

`Post.Tags` alanı (`Models/Post.cs`) virgülle ayrılmış düz bir string (`DataSeeder.cs`'te örnekler: `"dotnet,api,csharp"`, `"efcore,sqlite,dotnet"`, `"angular,typescript,frontend"`) — ayrı bir Tags tablosu yok. Bu nedenle filtreleme, EF Core'un SQLite'a çevirebileceği bir string-`Contains` sorgusuyla yapılacak (aşağıda detaylı), `Tags.Split(',')` gibi LINQ-to-SQL'e çevrilemeyen bir yöntem kullanılmayacak.

**Kullanıcıyla netleştirildi:** Az önce `POST /posts` için oluşturulan `IPostService`/`IPostRepository` çifti genişletilecek — `GET /posts` da artık `AppDbContext`'i doğrudan enjekte etmek yerine bu servis üzerinden çalışacak (önceki planda kasıtlı olarak dışarıda bırakılmıştı, ama altyapı zaten var olduğundan şimdi tutarlılık için dahil ediliyor). `GET /posts/{slug}` bu işin kapsamı dışında, dokunulmayacak.

## Yapılacak Değişiklikler

### 1. `src/DevBlog.Api/Repositories/IPostRepository.cs` — yeni metod eklenecek

```csharp
Task<(IReadOnlyList<Post> Items, int TotalCount)> GetAllAsync(int page, int pageSize, string? tag);
```

(`SlugExistsAsync`, `AddAsync` aynen kalır.)

### 2. `src/DevBlog.Api/Repositories/PostRepository.cs` — yeni metod eklenecek

`CommentRepository.GetAllAsync`'teki tuple-dönen sayfalama desenini takip eder; `Author` navigation'ı `Include` ile yükler (Service katmanında `p.Author.Username`'e erişilebilmesi için — lazy loading proxy'leri kullanılmıyor):

```csharp
public async Task<(IReadOnlyList<Post> Items, int TotalCount)> GetAllAsync(int page, int pageSize, string? tag)
{
    var query = db.Posts.Include(p => p.Author).OrderByDescending(p => p.PublishedAt).AsQueryable();

    if (!string.IsNullOrWhiteSpace(tag))
    {
        query = query.Where(p => ("," + p.Tags + ",").Contains("," + tag + ","));
    }

    var totalCount = await query.CountAsync();

    var items = await query
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .ToListAsync();

    return (items, totalCount);
}
```

`("," + p.Tags + ",").Contains("," + tag + ",")` deseni: `Tags` alanının başına/sonuna virgül ekleyip aranan tag'i de virgüllerle sararak karşılaştırıyor — böylece `"api"` araması `"graphapi,dotnet"` gibi yanlış bir alt-string eşleşmesi üretmiyor, tam tag eşleşmesi garanti ediliyor. Bu ifade EF Core tarafından SQL `LIKE`'a çevrilebiliyor (string `Contains`/`+` desteklenir), `Split()` gibi çevrilemeyen bir LINQ metodu kullanılmıyor.

### 3. `src/DevBlog.Api/Services/IPostService.cs` — yeni metod eklenecek

```csharp
Task<GetPostsResponse> GetPostsAsync(int page, int pageSize, string? tag);
```

### 4. `src/DevBlog.Api/Services/PostService.cs` — yeni metod eklenecek

`CommentService.GetAllAsync`'teki sayfalama-clamp + DTO-mapping desenini takip eder:

```csharp
public async Task<GetPostsResponse> GetPostsAsync(int page, int pageSize, string? tag)
{
    page = Math.Max(page, 1);
    pageSize = Math.Clamp(pageSize, 1, 100);

    var (items, totalCount) = await postRepository.GetAllAsync(page, pageSize, tag);

    var responseItems = items.Select(p => new PostSummaryResponse(
        p.Id, p.Title, p.Slug, p.Tags, p.PublishedAt, p.Author.Username));

    return new GetPostsResponse(
        responseItems,
        page,
        pageSize,
        totalCount,
        (int)Math.Ceiling(totalCount / (double)pageSize));
}
```

(`CreatePostAsync` aynen kalır.)

### 5. `src/DevBlog.Api/Endpoints/PostsEndpoint.cs` — yalnızca `GET /posts` handler'ı değişecek

`GET /posts/{slug}` ve `POST /posts` **dokunulmadan** kalır. `GET /posts`, `CommentsEndpoint.cs`'teki `GET /comments` tek-satırlık deseniyle birebir aynı şekilde yazılır:

```csharp
app.MapGet("/posts", async (IPostService postService, int page = 1, int pageSize = 10, string? tag = null) =>
    Results.Ok(await postService.GetPostsAsync(page, pageSize, tag)));
```

Yeni Response DTO'ları (Naming Convention: `Response` ile bitmeli), `CreatePostResponse`'un yanına eklenir — mevcut anonim `{Items, Page, PageSize, TotalCount, TotalPages}` şeklini birebir koruyor, yalnızca isimlendiriliyor (JSON çıktısı camelCase serileştirme yüzünden **değişmez**, frontend'in mevcut `PagedResult<PostSummary>`/`PostSummary` tüketimi bozulmaz):

```csharp
public record PostSummaryResponse(int Id, string Title, string Slug, string Tags, DateTime PublishedAt, string Author);
public record GetPostsResponse(IEnumerable<PostSummaryResponse> Items, int Page, int PageSize, int TotalCount, int TotalPages);
```

`Program.cs`'te `IPostRepository`/`IPostService` DI kaydı zaten mevcut (önceki işten) — bu adım için ek bir değişiklik gerekmez.

## Kapsam Dışı

- `GET /posts/{slug}` — dokunulmayacak (`AppDbContext` doğrudan enjekte etmeye devam edecek).
- Frontend — kullanıcı yalnızca backend endpoint'ini istedi; `post.service.ts`'e `tag` parametreli bir metod veya UI'da tag filtreleme kontrolü eklenmeyecek (istenirse ayrı bir iş olarak ele alınabilir).
- Ayrı bir normalize edilmiş `Tags` tablosu/many-to-many ilişkisi — şema değişikliği gerektirir, kapsam dışı; mevcut virgülle-ayrılmış string şeması korunuyor.
- Tag karşılaştırması case-sensitive bırakılacak (projenin diğer string eşleştirmeleriyle — slug, vs. — tutarlı); case-insensitive normalizasyon istenirse ayrı bir karar.

## Doğrulama (implementasyon sonrası)

1. **Önce**: `dotnet run` ile çalışan mevcut bir `DevBlog.Api` sürecini durdur (build'i kilitleyen süreç).
2. Backend'i çalıştır: `dotnet run --project src/DevBlog.Api/DevBlog.Api.csproj`.
3. `GET /posts?tag=dotnet` çağır → yalnızca `Tags` alanında tam `dotnet` tag'i geçen post'lar dönmeli (seed verisiyle: "Getting Started with .NET Minimal APIs" ve "Entity Framework Core with SQLite", ikisi de `dotnet` tag'ine sahip).
4. `GET /posts?tag=frontend` çağır → yalnızca "Angular Standalone Components Explained" dönmeli.
5. `GET /posts` (tag'siz) çağır → tüm post'lar öncekiyle aynı sırada, aynı sayfalama davranışıyla dönmeli (regresyon kontrolü).
6. `GET /posts?tag=api` çağır → yalnızca gerçekten `api` tag'ine sahip post dönmeli, örn. varsayımsal bir `"graphapi"` tag'i yanlışlıkla eşleşmemeli (alt-string yanlış-pozitif kontrolü).
7. `dotnet build DevBlog.slnx` ile derlemenin sorunsuz geçtiğini doğrula.
