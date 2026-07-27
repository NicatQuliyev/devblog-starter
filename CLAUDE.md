# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Projeye Genel Bakış

DevBlog Starter, .NET Minimal API backend ve Angular frontend içeren, JWT kimlik doğrulamalı örnek bir blog uygulamasıdır. Bir öğrenme/starter projesidir, production'a hazır değildir — kodda `// TODO` ile işaretlenmiş kısımlar bilinçli sadeleştirmelerdir (bkz. Mimari Kararlar → Bilinen Borçlar).

**Stack:** Backend `src/DevBlog.Api` — .NET 9 Minimal API, EF Core, SQLite, JWT bearer auth. Frontend `devblog-ui` — Angular 22, standalone component'ler, RxJS, Bootstrap 5 (stil için).

### Çalıştırma Komutları

Backend:
```bash
dotnet run --project src/DevBlog.Api/DevBlog.Api.csproj    # API'yi çalıştırır (başlangıçta migration + seed uygular)
dotnet build DevBlog.slnx                                   # build
```
`https://localhost:56266` / `http://localhost:56267` üzerinde çalışır (`Properties/launchSettings.json`).

EF Core migration komutları:
```bash
dotnet ef migrations add <Name> --project src/DevBlog.Api/DevBlog.Api.csproj
dotnet ef database update --project src/DevBlog.Api/DevBlog.Api.csproj
```
Migration'lar uygulama açılışında otomatik uygulanır (`Program.cs` içinde `db.Database.Migrate()`), `DataSeeder.Seed(db)` ilk çalıştırmada admin kullanıcı + örnek post/yorum verisini ekler (herhangi bir kullanıcı zaten varsa atlanır).

Frontend:
```bash
cd devblog-ui
npm install
npm start          # ng serve (development config, varsayılan http://localhost:4200)
npm run build      # ng build (varsayılan production config)
npm run watch      # ng build --watch --configuration development
```

### Notlar
- Kök `README.md` Türkçe yazılmış ve .NET 10 belirtiyor; ancak `DevBlog.Api.csproj` gerçekte `net9.0` hedefliyor — target framework için `.csproj`'a güvenin, README'ye değil.
- `docs/` ve `.github/workflows/` şu an sadece placeholder README içeriyor — henüz CI/CD kurulmamış.

## Mimari Kararlar

### Mevcut Durum

Backend'de endpoint'ler özellik bazında statik sınıflar olarak gruplanıyor, her biri bir `Map(WebApplication app)` metoduna sahip (`Endpoints/PostsEndpoint.cs`, `CommentsEndpoint.cs`, `AuthEndpoint.cs`), ve `Program.cs`'in sonunda bağlanıyor. Controller yok. Request/response DTO'ları, kullanıldıkları endpoint dosyasının altında `record` olarak tanımlanıyor (örn. `CreatePostRequest` → `PostsEndpoint.cs`, `LoginRequest` → `AuthEndpoint.cs`).

Endpoint'ler: `GET /posts`, `GET /posts/search` (arama), `GET /posts/{slug}`, `POST /posts` (korumalı), `POST /posts/{slug}/like`, `GET /comments`, `POST /posts/{slug}/comments`, `POST /auth/login`.

Hedef Service/Repository katmanı kısmen uygulanmış durumda: `Services/` (`IPostService`, `ICommentService`, `ILikeService`) ve `Repositories/` (`IPostRepository`, `ICommentRepository`, `IPostLikeRepository`) mevcut ve `Program.cs`'te DI ile kayıtlı. `GET /posts`, `GET /posts/search`, `POST /posts`, `POST /posts/{slug}/like` ve `GET /comments` bu katmanları kullanıyor; `GET /posts/{slug}`, `POST /posts/{slug}/comments` ve tüm `AuthEndpoint` handler'ları hâlâ `AppDbContext`'i doğrudan enjekte ediyor (bkz. Bilinen Borçlar).

Veri modeli (`Models/`): `User` 1—* `Post` 1—* `Comment`, ayrıca `Post` 1—* `PostLike` (IP hash'i bazlı, aynı kullanıcının beğenisi tekrar sayılmıyor). İlişkiler `AppDbContext.OnModelCreating` içinde yapılandırılıyor (`Post.Slug` ve `Post.PublishedAt` üzerinde index, `Post.Author` ve `Comment.Post` için FK). SQLite dosyası (`devblog.db`) API projesinin çalışma dizininde tutuluyor.

Auth JWT bearer ile yapılıyor (`Microsoft.AspNetCore.Authentication.JwtBearer`), `POST /auth/login` token üretiyor, korumalı endpoint'lerde `.RequireAuthorization()` kullanılıyor (şu an sadece `POST /posts`). Claim'ler: `NameIdentifier` (user id), `Name`, `Role`.

Frontend'de standalone component'ler `loadComponent` ile lazy route olarak yükleniyor (`app.routes.ts`): `post-list`, `post-detail`, `login` (`src/app/pages/` altında). İki servis (`src/app/services/`): `PostService` (`/posts*` için tipli HTTP çağrıları) ve `AuthService` (login/logout, token saklama) + `authInterceptor` fonksiyonel HTTP interceptor'ı (bearer token ekliyor, `app.config.ts` içinde `provideHttpClient(withInterceptors([...]))` ile kayıtlı).

### Hedef Mimari

Backend için hedeflenen katmanlama:

```
Endpoint  →  Service (iş mantığı)  →  Repository (veri erişimi)  →  AppDbContext
```

- **Endpoint**: yalnızca HTTP request/response, model binding ve authorization ile ilgilenir. İş mantığı veya sorgu içermez.
- **Service**: iş kurallarını, doğrulamaları ve orkestrayonu içerir. Repository'ler üzerinden çalışır.
- **Repository**: `AppDbContext`'e erişen tek katmandır; veri erişim mantığı (query, ekleme, güncelleme) burada yaşar.
- **Kural: `AppDbContext` doğrudan bir endpoint'e enjekte edilemez.** Endpoint'ler `AppDbContext`'i değil, bir Service bağımlılığını almalıdır.

Yeni endpoint/özellik eklenirken bu katmanlama izlenmelidir.

### Bilinen Borçlar

Aşağıdakiler mevcut kodda hedef mimariye veya production standartlarına henüz uymuyor; sessizce "düzeltilmemeli", kullanıcıyla konuşulmadan kapsam dışı refactor yapılmamalı:

- **Hedef mimariye kısmen uyulmuyor:** `Services/` ve `Repositories/` katmanları var ve bazı endpoint'ler (`GET /posts`, `GET /posts/search`, `POST /posts`, `POST /posts/{slug}/like`, `GET /comments`) bunları kullanıyor. Ama `GET /posts/{slug}`, `POST /posts/{slug}/comments` ve tüm `AuthEndpoint` handler'ları hâlâ `AppDbContext`'i doğrudan enjekte ediyor ve sorguları doğrudan endpoint içinde çalıştırıyor. Bu, yukarıdaki hedef mimariye göre bilinen, kısmi bir borçtur.
- ~~Şifreler base64 ile encode edilip düz metin gibi karşılaştırılıyor (`DataSeeder.cs`, `AuthEndpoint.cs`), gerçek hashing yok.~~ **Çözüldü:** `Microsoft.AspNetCore.Identity.PasswordHasher<User>` (PBKDF2-HMACSHA256) ile gerçek salted hashing uygulandı (bkz. `docs/plan-password-hashing.md`).
- JWT imzalama secret'ı `Program.cs` ve `AuthEndpoint.cs` içinde ayrı ayrı hardcoded string olarak duruyor (ikisi senkron tutulmalı; config'e taşınmalı).
- CORS herhangi bir origin/method/header'a izin veriyor.
- ~~`POST /posts` içinde slug benzersizliği doğrulanmıyor.~~ **Çözüldü:** `PostService.CreatePostAsync`, `IPostRepository.SlugExistsAsync` ile slug çakışmasını kontrol edip `409 Conflict` dönüyor.
- Frontend JWT'yi httpOnly cookie yerine `localStorage`'da tutuyor.
- **Naming convention'a uyulmuyor:** tüm endpoint'lerdeki response'lar isimlendirilmiş `Response` record'ları yerine anonim `new { ... }` nesneleri olarak dönüyor (örn. `AuthEndpoint`, `PostsEndpoint`, `CommentsEndpoint`). Naming Convention bölümündeki `Response` kuralına göre bilinen bir borçtur.

## Naming Convention

### Backend (C#)

- Namespace: `DevBlog.Api`, `DevBlog.Api.Data`, `DevBlog.Api.Endpoints`, `DevBlog.Api.Models`.
- Sınıflar PascalCase (`Post`, `User`, `Comment`, `AppDbContext`, `DataSeeder`).
- Endpoint sınıfları `<Özellik>Endpoint` statik sınıf olarak, `Endpoints/` altında bir dosya, tek bir `Map(WebApplication app)` metodu ile tanımlanır.
- DTO'lar `record` olarak, kullanıldıkları endpoint dosyasının altında, `<Fiil><Özellik>Request` şeklinde adlandırılır (örn. `CreatePostRequest`, `CreateCommentRequest`, `LoginRequest`) — ayrı bir dosyaya çıkarılmaz.
- Response amaçlı DTO `record`'ları **`Response` kelimesi ile bitmelidir** (örn. `CreatePostResponse`, `LoginResponse`).
- Migration dosyaları zaman damgası öneki + PascalCase açıklayıcı isim ile adlandırılır (örn. `20260703143649_InitialCreate`).
- Property'ler PascalCase; `Nullable` etkin, varsayılan değerler `= ""` veya `= null!` ile veriliyor.

### Frontend (Angular/TypeScript)

- Dosya adları kebab-case, Angular konvansiyonu: `<isim>.component.ts` / `.html`, `<isim>.service.ts`.
- Sınıf adları PascalCase + suffix (`PostListComponent`, `AuthService`, `PostService`).
- Interface'ler PascalCase, `I` öneki kullanılmaz (`PostSummary`, `PagedResult<T>`, `PostDetail`, `Comment`).
- Klasör yapısı: route'lu sayfa component'leri `pages/<özellik>/` altında, injectable servisler `services/` altında.
- Fonksiyonel interceptor'lar `<isim>Interceptor` şeklinde adlandırılır ve ilişkili olduğu servisle aynı dosyada export edilir (`authInterceptor` → `auth.service.ts`).
- Route'lar `loadComponent` ile lazy yüklenir.

## Güvenlik Gereksinimleri

Hedeflenen güvenlik pratikleri ve mevcut durumları backend ve frontend için ayrı bölümler halinde aşağıda listelenmiştir. Projede henüz karşılanmayanlar **Bilinen Borç** olarak işaretlenmiştir; kullanıcıyla konuşulmadan kapsam dışı güvenlik refactor'ü yapılmamalıdır.

### Backend

#### Input Validation Filters

Hedef: Tüm request DTO'ları (`CreatePostRequest`, `CreateCommentRequest`, `LoginRequest` vb.) endpoint handler'ına ulaşmadan önce doğrulanmalı (zorunlu alanlar, uzunluk/format kısıtları) — örn. DataAnnotations + bir validation filter/middleware ya da FluentValidation.

**Bilinen Borç:** Şu an hiçbir input validation mekanizması yok; DTO'lar doğrudan handler içinde, doğrulama yapılmadan kullanılıyor (örn. `PostsEndpoint.cs` içindeki `CreatePostRequest`). `CreateCommentRequest`'teki `AuthorName`/`Body` için uzunluk sınırları özellikle önemlidir, çünkü bu, kimlik doğrulaması olmayan tek yazma endpoint'idir (bkz. Authentication & Authorization).

#### Authentication & Authorization

Hedef: İçerik-oluşturma endpoint'leri (`POST /posts` gibi, tek admin'e ait) `.RequireAuthorization()` ile korunmalı, gerekli yerlerde rol bazlı yetkilendirme (`Role` claim'i) uygulanmalı. `POST /posts/{slug}/comments` ise **kasıtlı olarak anonim/misafir** bir endpoint'tir — uygulamada hiçbir kayıt (registration) endpoint'i yoktur, tek kullanıcı seed edilen admin'dir; buraya JWT auth eklenmemelidir, çünkü bu pratikte "sadece admin yorum yapabilir" anlamına gelir ve yorumların misafir kullanıcılara açık olması gereken ürün amacına aykırıdır. Bunun yerine input validation (bkz. Input Validation Filters) ve rate limiting (bkz. Rate Limiting) ile korunmalıdır. Yorum moderasyonu (admin onayı, silme/gizleme) şu an kapsam dışıdır — ayrı bir özellik kararı gerektirir, bu güvenlik borcunun bir parçası değildir.

Mevcut Durum: JWT bearer auth kurulu (bkz. Mimari Kararlar), `POST /posts` korunuyor. `POST /posts/{slug}/comments` korumasız — bu bir eksiklik değil, kasıtlı bir tasarım kararıdır (`CreateCommentRequest`'teki `AuthorName` serbest metin, `Comment` modelinde `User`'a FK yok).

**Bilinen Borç:** Rol bazlı yetkilendirme (`Role` claim'i) hiç kullanılmıyor. (Şifre hashing sorunu artık çözüldü — bkz. Mimari Kararlar → Bilinen Borçlar.)

#### Rate Limiting

Hedef: Özellikle `/auth/login` ve `POST /posts/{slug}/comments` için rate limiting (örn. ASP.NET Core'un yerleşik `Microsoft.AspNetCore.RateLimiting` middleware'i) uygulanmalı. Yorum endpoint'i kimlik doğrulaması gerektirmeyen tek yazma endpoint'i olduğundan (bkz. Authentication & Authorization), IP başına rate limiting açısından en az `/auth/login` kadar öncelikli sayılmalı. İleride honeypot alanı veya minimum gönderim-süresi kontrolü gibi hafif bir anti-bot önlemi de düşünülebilir; CAPTCHA bu öğrenme projesi için kapsam dışı/aşırı mühendislik olarak değerlendirilmiştir.

**Bilinen Borç:** Projede hiçbir rate limiting mekanizması yok.

#### CORS (Cross-Origin Resource Sharing)

Hedef: Sadece bilinen frontend origin'lerine, gerekli method ve header'lara izin veren kısıtlı bir CORS politikası.

**Bilinen Borç:** `Program.cs` içinde `AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()` ile herhangi bir origin'e tam izin veriliyor (zaten Mimari Kararlar → Bilinen Borçlar altında kayıtlı, güvenlik gereksinimi bağlamında burada da listelenmiştir).

#### Secure Error Handling

Hedef: Global bir exception handling middleware (`UseExceptionHandler` / `IExceptionHandler`) ile hatalar yakalanmalı, client'a stack trace veya iç implementasyon detayları sızdırılmadan genel bir hata mesajı dönülmeli.

**Bilinen Borç:** Projede global bir exception handler yok; beklenmeyen hatalarda ASP.NET Core'un varsayılan davranışına (development ortamında detaylı hata sayfası dahil) güveniliyor.

#### Strong Parameter Binding

Hedef: Endpoint'ler yalnızca beklenen alanları içeren, minimal DTO'lara bind etmeli; DTO alanları için tip/uzunluk sınırları tanımlanmalı ve mass-assignment'a karşı açık/dar alan listesi korunmalı.

Mevcut Durum: Endpoint'ler EF entity'lerine (`Post`, `Comment`) değil, ayrı `record` request DTO'larına bind ediyor (örn. `CreatePostRequest`) — bu kısım hedefe kısmen uyuyor.

**Bilinen Borç:** DTO alanlarında uzunluk/format sınırı tanımlı değil (bkz. Input Validation Filters).

#### Security Headers

Hedef: Standart güvenlik response header'ları (`X-Content-Type-Options`, `X-Frame-Options`, `Content-Security-Policy`, `Strict-Transport-Security` vb.) eklenmeli.

**Bilinen Borç:** Projede security header middleware'i yok, response'lara hiçbir güvenlik header'ı eklenmiyor.

### Frontend

Aşağıdaki maddeler `devblog-ui` kod tabanında doğrulanmış, en kritik öncelikli eksiklerdir. Angular tarafı varsayılan template interpolation (`{{ }}`) kullandığı ve hiçbir yerde `[innerHTML]`/`bypassSecurityTrustHtml`/`DomSanitizer` çağrısı bulunmadığı için doğrudan XSS render riski yoktur — bu iyi durum korunmalı, yeni kod bu deseni bozmamalıdır. Misafir kullanıcıların girdiği yorum içeriği (`AuthorName`/`Body`, bkz. Backend → Authentication & Authorization) bu güvenli render deseninin en çok önem taşıdığı veridir — yorum render'ında `innerHTML`/`DomSanitizer` asla kullanılmamalıdır.

#### Route Guard / İstemci Tarafı Yetkilendirme

Hedef: Kimlik doğrulama gerektiren route'lar (örn. post/yorum oluşturma) `CanActivate` tabanlı bir auth guard ile korunmalı; token yokken/geçersizken kullanıcı login sayfasına yönlendirilmeli.

**Bilinen Borç:** `devblog-ui/src/app/` içinde hiçbir `*.guard.ts` dosyası yok, `app.routes.ts` içindeki route'ların hiçbiri `canActivate` kullanmıyor. Şu an yalnızca backend'in `.RequireAuthorization()` kontrolüne güveniliyor; UI seviyesinde kimlik doğrulama olmadan korumalı sayfalara erişimi engelleyen bir mekanizma yok.

#### Content Security Policy / Güvenlik Meta Etiketleri

Hedef: `index.html` içine en azından bir `Content-Security-Policy` meta etiketi (script/style/img kaynaklarını kısıtlayan) eklenmeli; mümkünse `X-Content-Type-Options` gibi ek header'lar sunucu/hosting seviyesinde ayarlanmalı.

**Bilinen Borç:** `devblog-ui/src/index.html` içinde `charset` ve `viewport` dışında hiçbir güvenlik meta etiketi yok — CSP tanımlı değil.

#### Token Expiry Kontrolü ve Global 401 Handling

Hedef: `AuthService`, JWT'nin `exp` claim'ini decode edip kontrol etmeli (süresi dolmuş token'la istek atılmamalı); ayrıca bir HTTP interceptor, backend'den dönen 401/403 yanıtlarını yakalayıp otomatik logout + login'e yönlendirme yapmalı.

**Bilinen Borç:** `auth.service.ts` içindeki `isLoggedIn()` yalnızca token'ın varlığını kontrol ediyor, expiry kontrolü yok. `authInterceptor` yalnızca isteklere token ekliyor; response tarafında 401/403 yakalayan bir mantık yok. (Token'ın `localStorage`'da tutulması zaten Mimari Kararlar → Bilinen Borçlar altında kayıtlı; bu madde onun response-handling tarafını tamamlıyor.)

#### Dependency / Bağımlılık Güvenlik Taraması

Hedef: `package.json` içine `npm audit` çalıştıran bir script eklenmeli ve/veya Dependabot (`.github/dependabot.yml`) ile bağımlılık güvenlik açıkları düzenli taranmalı.

**Bilinen Borç:** `devblog-ui/package.json` içinde audit için tanımlı bir script yok; `.github/workflows/` şu an yalnızca placeholder README içeriyor, Dependabot config yok.

## Test Stratejisi

Şu an bu repo'da otomatik test yok:

- **Backend**: `DevBlog.slnx` içinde tek proje var (`DevBlog.Api`), test projesi tanımlı değil. `dotnet test` çalıştırılabilecek bir hedef yok.
- **Frontend**: `angular.json` içinde `test` architect'i yapılandırılmamış, hiçbir `*.spec.ts` dosyası yok. `ng test` şu an çalışmaz.

Bu nedenle:
- Var olan test komutlarını varsaymayın — çalıştırmadan önce ilgili proje/konfigürasyonun var olduğunu doğrulayın.
- Test eklenmesi istenirse, önce test projesi/konfigürasyonu kurulmalıdır (backend için xUnit + WebApplicationFactory, frontend için Angular'ın varsayılan Karma/Jasmine kurulumu makul başlangıç noktalarıdır), mevcut bir test altyapısına ekleme yapılıyormuş gibi davranılmamalıdır.

### Hedef Test Stratejisi

- Backend testleri **xUnit** ile yazılır.
- Coverage hedefi: **en az %70**.
- Tüm endpoint'ler **integration test** ile kapsanmalıdır (örn. `WebApplicationFactory` üzerinden `PostsEndpoint`, `CommentsEndpoint`, `AuthEndpoint`'teki her route için).

### Bilinen Borç

Şu an hiç test olmadığından (yukarıdaki "Şu an bu repo'da otomatik test yok" durumu), yukarıdaki hedefin tamamı karşılanmıyor — %70 coverage hedefi ve endpoint'lerin integration test ile kapsanması bilinen bir borçtur.
