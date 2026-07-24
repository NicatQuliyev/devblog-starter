# Plan: Post Beğeni Sayacı (Like Counter)

> **Durum:** Uygulandı.

## Context

Kullanıcıların post'ları beğenebilmesi için bir "like" özelliği eklendi. İş, `lead-orchestrator` üzerinden `backend-specialist` ve `frontend-specialist` subagent'larına dağıtılarak paralel yürütüldü; iki tarafa da aynı API sözleşmesi (`POST /posts/{slug}/like` → `{ likeCount, alreadyLiked }`, `PostSummaryResponse`/`PostDetail` üzerinde `likeCount`/`hasLiked`) verildi ki birbirlerini beklemeden tutarlı çalışabilsinler.

Ürün gereksinimi: yorumlar gibi (bkz. CLAUDE.md → Authentication & Authorization) beğeni de **kimlik doğrulaması gerektirmeyen, misafir kullanıcıya açık** bir işlem olmalı — uygulamada tek admin kullanıcı var, kayıt (registration) endpoint'i yok, dolayısıyla "sadece admin beğenebilir" pratik olarak anlamsız olurdu.

## Mimari Kararlar

### 1. Ayrı `PostLike` tablosu, cache'lenmiş `LikeCount` alanı yok

`Post` modeline `LikeCount` alanı eklemek yerine ayrı bir `PostLikes` tablosu oluşturuldu; sayaç her zaman bu tablodan türetiliyor (`COUNT`).

**Neden:** Cache'lenmiş bir sayaç alanı, tekrar-beğeni önleme mantığıyla senkron tutulması gereken ikinci bir kaynak-of-truth yaratır (race condition ve drift riski). Ayrı tablo hem sayacı güvenilir kılıyor hem de "bu IP zaten beğenmiş mi" sorusunu aynı veriden cevaplamayı sağlıyor.

### 2. IP hash bazlı tekrar-beğeni önleme, auth zorunlu değil

`PostLike` satırı `PostId` + `IpHash` (istek yapan IP'nin hash'i) taşıyor, `(PostId, IpHash)` üzerinde **unique index** var. `POST /posts/{slug}/like` anonim/misafir bir endpoint — `.RequireAuthorization()` yok.

**Neden:** Yorum endpoint'iyle aynı tasarım kararı (bkz. CLAUDE.md): tek kullanıcı admin olduğu için auth zorunlu tutmak, "sadece admin beğenebilir" anlamına gelir ve ürün amacına aykırı olur. IP hash, ham IP'yi DB'de saklamadan (gizlilik) makul bir tekrar-beğeni önleme sağlıyor.

### 3. Endpoint her zaman `200 OK` döner, tekrar beğenide `409` değil

Aynı IP tekrar beğenirse endpoint hata değil, `AlreadyLiked: true` ile mevcut sayaçla `200 OK` döndürüyor (idempotent).

**Neden:** Frontend'in "zaten beğenmiş" durumunu bir hata olarak değil, normal bir state olarak ele alması daha basit ve kullanıcı deneyimi için daha az sürtünmeli.

### 4. Hedef mimari (Endpoint → Service → Repository → AppDbContext) yeni kod için uygulandı, mevcut borçlara dokunulmadı

Yeni `ILikeService`/`LikeService` ve `IPostLikeRepository`/`PostLikeRepository` katmanları eklendi; `POST /posts/{slug}/like` handler'ı yalnızca `ILikeService`'e bağımlı, `AppDbContext`'i doğrudan enjekte etmiyor.

**Neden:** CLAUDE.md → Mimari Kararlar → Hedef Mimari, yeni endpoint/özellik eklenirken katmanlamanın izlenmesini istiyor. Ancak `GET /posts/{slug}` gibi mevcut handler'lar zaten `AppDbContext`'i doğrudan enjekte ediyor (bilinen borç) — bu handler'a `LikeCount`/`HasLiked` alanları eklenirken *sadece* `IPostLikeRepository` ek enjeksiyonu yapıldı, handler'ın kendisi refactor edilmedi. Kapsam dışı refactor, CLAUDE.md'nin açık talimatı gereği yapılmadı.

### 5. Frontend'de optimistic update yok

Beğeni butonuna tıklandığında sayaç/`hasLiked` yalnızca backend'den gerçek cevap geldikten sonra güncelleniyor; istek başarısız olursa yalnızca loading state sıfırlanıyor.

**Neden:** Backend zaten idempotent (`AlreadyLiked` ile güvenli tekrar deneme) olduğu için optimistic update'in getirdiği ek karmaşıklık (rollback mantığı vb.) gereksiz.

## Yapılan Değişiklikler

### Backend (`src/DevBlog.Api`)

**Yeni dosyalar:**
- `Models/PostLike.cs` — yeni entity (`PostId`, `IpHash`, `CreatedAt`)
- `Repositories/IPostLikeRepository.cs`, `Repositories/PostLikeRepository.cs`
- `Services/ILikeService.cs`, `Services/LikeService.cs`
- `Migrations/20260724123340_AddPostLike.cs` (+ `.Designer.cs`)

**Değiştirilen dosyalar:**
- `Models/Post.cs` — `ICollection<PostLike> Likes` navigasyon property eklendi.
- `Data/AppDbContext.cs` — `DbSet<PostLike> PostLikes`, `Post 1—* PostLike` ilişkisi (Comment ile aynı desen), `(PostId, IpHash)` üzerinde unique index.
- `Repositories/IPostRepository.cs` / `PostRepository.cs` — `GetBySlugAsync(string slug)` eklendi (`LikeService`'in slug'dan `PostId` çözmesi için).
- `Services/PostService.cs` — `IPostLikeRepository` enjekte edildi; `GetPostsAsync` beğeni sayılarını toplu (`GroupBy`, N+1'den kaçınarak) dolduruyor.
- `Endpoints/PostsEndpoint.cs`:
  - Yeni `POST /posts/{slug}/like` — anonim, `ILikeService` üzerinden çalışıyor, post yoksa `404`, varsa her zaman `200 OK` + `LikePostResponse`.
  - `GET /posts/{slug}` (mevcut borçlu handler) — refactor edilmeden, yalnızca `IPostLikeRepository` ek enjeksiyonuyla anonim projeksiyona `LikeCount`/`HasLiked` eklendi.
  - `PostSummaryResponse`'a `LikeCount: int` eklendi.
  - Yeni `record LikePostResponse(int LikeCount, bool AlreadyLiked)`.
- `Program.cs` — `IPostLikeRepository`/`PostLikeRepository`, `ILikeService`/`LikeService` DI kaydı.

**Migration:** `20260724123340_AddPostLike` — yalnızca yeni `PostLikes` tablosunu oluşturuyor, mevcut tabloları/sütunları değiştirmiyor (veri kaybı riski yok, `ef-migration-guard` kontrol listesine göre ek onay gerekmedi). `dotnet ef database update` çalıştırılmadı; migration uygulama açılışında (`db.Database.Migrate()`) otomatik uygulanacak.

```
PostLikes
  Id          INTEGER PK (autoincrement)
  PostId      INTEGER NOT NULL FK -> Posts.Id (ON DELETE CASCADE)
  IpHash      TEXT NOT NULL
  CreatedAt   TEXT NOT NULL
  UNIQUE INDEX (PostId, IpHash)
```

### Frontend (`devblog-ui`)

**Değiştirilen dosyalar:**
- `src/app/services/post.service.ts` — `PostSummary.likeCount`, `PostDetail.hasLiked`, yeni `PostLikeResponse` interface, `likePost(slug): Observable<PostLikeResponse>` (`POST /posts/{slug}/like`).
- `src/app/pages/post-list/post-list.component.ts` / `.html` — `likingSlugs: Set<string>` ile satır bazlı "işlemde" durumu, `likePost(post)` metodu.
- `src/app/pages/post-detail/post-detail.component.ts` / `.html` — `isLiking` flag'i, `likePost()` metodu; `hasLiked` true iken buton disabled ve metin "👍 Beğenildi (N)", değilse "👍 Beğen (N)".

Mevcut güvenli render deseni (yalnızca `{{ }}` interpolation, `innerHTML`/`DomSanitizer` yok) korunarak yeni UI eklendi.

## Kapsam Dışı

- `POST /posts/{slug}/like` için rate limiting — CLAUDE.md'de zaten genel bir bilinen borç (`/auth/login` ve yorum endpoint'i için de yok); like endpoint'i aynı riski taşıyor (IP hash spoof edilebilir, rate limiting olmadan spam mümkün). Kullanıcı onayı olmadan eklenmedi.
- `POST /posts/{slug}/like` için input validation filtresi — endpoint'in request body'si yok (yalnızca route parametresi), bu nedenle mevcut Input Validation Filters borcunun kapsamına doğrudan girmiyor.
- `PostsEndpoint`, `CommentsEndpoint`, `AuthEndpoint`'teki diğer `AppDbContext`-doğrudan-enjeksiyon handler'larının Service/Repository katmanına taşınması — genel mimari borç, bu plana dahil edilmedi.
- Diğer bilinen borçlar (CORS, security header'lar, global exception handling, route guard, CSP, JWT expiry/401 handling, npm audit/Dependabot) — dokunulmadı.

## Doğrulama

1. Backend: `dotnet build DevBlog.slnx` — 0 hata, 0 uyarı ile derlendi.
2. Frontend: `npx ng build --configuration development` — `post-list` ve `post-detail` lazy chunk'ları sorunsuz derlendi.
3. Backend ve frontend'in gerçek çalışan API üzerinden uçtan uca (canlı `ng serve` + `dotnet run`) birlikte testi **henüz yapılmadı** — bu görev sırasında frontend, backend tamamlanmadan statik olarak geliştirildiği için yalnızca derleme doğrulaması yapıldı. Bir sonraki adım olarak önerilir:
   - API'yi ayağa kaldırıp (`dotnet run --project src/DevBlog.Api/DevBlog.Api.csproj`) migration'ın otomatik uygulandığını doğrulamak,
   - `ng serve` ile post listesi ve detay sayfasında beğeni butonunun gerçek response ile (`likeCount`/`alreadyLiked`/`hasLiked` alan adları) doğru çalıştığını manuel test etmek,
   - aynı post'u aynı IP'den iki kez beğenip sayacın artmadığını, `AlreadyLiked`/`hasLiked` davranışının UI'da doğru yansıdığını kontrol etmek.

Not: `npm run build` (production config) bu görevden bağımsız, önceden var olan bir sorun nedeniyle başarısız oluyor (`environment.production.ts` dosyası `angular.json`'daki `fileReplacements` için eksik) — kapsam dışı, düzeltilmedi.
