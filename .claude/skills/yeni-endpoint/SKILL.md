---
name: yeni-endpoint
description: DevBlog Starter backend'ine (src/DevBlog.Api) CLAUDE.md'deki hedef mimariye (Endpoint → Service → Repository → AppDbContext) uygun, adım adım ve her adımda onay alınarak yeni bir endpoint ekler — kullanıcı `/yeni-endpoint <HTTP metodu> <route>` şeklinde çağırdığında tetiklenir (örn. `/yeni-endpoint DELETE /posts/{slug}`, `/yeni-endpoint POST /posts/{slug}/comments/{id}/hide`).
---

# Yeni Endpoint Skill'i

Bu skill, verilen bir HTTP metodu + route için DevBlog Starter backend'ine CLAUDE.md → Mimari Kararlar → Hedef Mimari'ye tam uyumlu bir endpoint planlar ve uygular: **Endpoint (HTTP) → Service (iş mantığı) → Repository (veri erişimi) → AppDbContext**. Var olan bazı endpoint'lerin bu katmanlamaya uymaması (bilinen borç, bkz. CLAUDE.md) **yeni koda gerekçe olarak kullanılmaz** — yeni endpoint her zaman hedef mimariye göre yazılır, mevcut borcu tekrar üretmez.

## Girdi Formatı

Kullanıcı skill'i `/yeni-endpoint <METHOD> <route>` şeklinde çağırır (örn. `/yeni-endpoint POST /posts/{slug}/comments/{id}/hide`). Girdi eksik veya belirsizse (method yok, route yok, route'un hangi kaynağa ait olduğu anlaşılmıyor) koda geçmeden önce netleştirici bir soru sor — varsayımla devam etme.

## Süreç

### 1. Analiz (kod değiştirmeden önce)

- Route'un hangi mevcut özelliğe ait olduğunu belirle (`Posts`, `Comments`, `Auth`, veya tamamen yeni bir kaynak). Mevcut `Endpoints/*.cs`, `Services/*.cs`, `Repositories/*.cs`, `Models/*.cs` dosyalarını oku — benzer bir endpoint zaten varsa (örn. yeni endpoint `PostsEndpoint`'e ait olacaksa `PostsEndpoint.cs` + `IPostService`/`PostService` + `IPostRepository`/`PostRepository`'yi oku) isimlendirme ve stil tutarlılığı için referans al.
- Yeni bir veri modeli/tablo gerekiyorsa (yeni entity, yeni sütun, yeni ilişki) bunu **açıkça tespit et ve kullanıcıya bildir** — migration adımı gerekeceğini planına ekle, ama migration'ın kendisini oluşturmadan/uygulamadan önce `ef-migration-guard` skill'ini devreye sok (bkz. Adım 4.5).
- Aşağıdaki soruları kod okuyarak veya gerekirse kullanıcıya sorarak netleştir:
  - **Authorization:** Bu endpoint kimlik doğrulama gerektiriyor mu? (`.RequireAuthorization()`, gerekirse rol kontrolü). CLAUDE.md → Authentication & Authorization'daki mevcut kararı emsal al: içerik oluşturma/değiştirme/silme gibi admin'e ait işlemler korunmalı; `POST /posts/{slug}/comments` gibi kasıtlı-anonim bir tasarım varsa onu örnek gösterme, her endpoint'in kendi ihtiyacına göre karar ver. Belirsizse kullanıcıya sor, varsayma.
  - **Request/Response şekli:** Hangi alanlar request'te gerekli, response'ta ne dönülecek.
  - **Girdi doğrulama ihtiyacı:** Yeni DTO'nun hangi alanları için (uzunluk, format, zorunluluk) makul kısıtlar var. Not: repoda henüz genel bir validation filter/middleware altyapısı yok (CLAUDE.md → Bilinen Borç). Bu skill o altyapıyı kurmaz; bunun yerine yeni endpoint'in DTO'suna handler/service içinde **minimal, elle yazılmış doğrulama** (örn. boş/null kontrolü, uzunluk sınırı) eklemeyi planına dahil eder ve bunu ayrı bir onay adımı olarak sunar (bkz. Adım 4.3).

### 2. Plan sun ve onay al (zorunlu, koddan önce)

Aşağıdaki bilgileri içeren kısa bir plan sun, **kullanıcı onaylamadan hiçbir dosyaya dokunma**:

- Route, HTTP metodu, hangi endpoint dosyasına ekleneceği (mevcut dosya veya yeni `<Özellik>Endpoint.cs`).
- Request DTO adı/alanları (`<Fiil><Özellik>Request` konvansiyonuna uygun) ve Response DTO adı/alanları (**`Response` ile bitmeli** — CLAUDE.md → Naming Convention; mevcut kodda bazı endpoint'lerin anonim `new {}` dönmesi bir borçtur, yeni kod bunu tekrar etmez).
- Authorization kararı ve gerekçesi.
- Service katmanında eklenecek/değişecek metod imzası (`I<Özellik>Service`).
- Repository katmanında eklenecek/değişecek metod imzası (`I<Özellik>Repository`) — `AppDbContext`'e sadece repository'nin erişeceğini teyit et.
- Planlanan minimal input validation kuralları (varsa).
- Yeni bir model/migration gerekip gerekmediği.
- `Program.cs`'te DI kaydı gerekip gerekmediği (yeni Service/Repository ise evet).

Kullanıcı planı onaylamadan (değişiklik isterse revize edip tekrar sun) sonraki adıma geçilmez.

### 3. Adım adım uygulama (her adımdan önce ayrı onay)

Plan onaylandıktan sonra bile, **her uygulama adımı kendi içinde ayrı bir onay gerektirir** — hepsini tek seferde yazıp sunma. Aşağıdaki sırayı izle, uygulanabilir olmayan adımları (örn. yeni repository gerekmiyorsa) atla ve neden atlandığını belirt:

1. **Model/migration (gerekiyorsa):** Model değişikliğini göster, `ef-migration-guard` skill'indeki süreci uygula (non-nullable sütun / veri kaybı kontrolleri dahil), migration'ı sadece kullanıcı onayıyla oluştur ve uygula. Onay al.
2. **Repository:** `I<Özellik>Repository`'ye yeni metod imzasını ekle, `<Özellik>Repository` içinde implementasyonu yaz. Sadece burada `AppDbContext` kullanılır. Değişikliği göster, onay al.
3. **Service:** `I<Özellik>Service`'e yeni metod imzasını ekle, `<Özellik>Service` içinde iş mantığını (doğrulama, orkestrasyon, repository çağrısı) yaz — minimal input validation kuralları burada uygulanır. Değişikliği göster, onay al.
4. **Endpoint:** İlgili `Endpoints/*.cs` dosyasına `app.Map<Method>(...)` handler'ını ekle — yalnızca model binding, `ClaimsPrincipal`/authorization, service çağrısı ve response mapping içerir; iş mantığı veya doğrudan sorgu içermez. Request/Response record'larını dosyanın altına ekle. Değişikliği göster, onay al.
5. **DI kaydı:** Yeni Service/Repository arayüzü/implementasyonu varsa `Program.cs`'e `AddScoped<I..., ...>()` satırını ekle. Değişikliği göster, onay al.
6. **Doğrulama:** `dotnet build DevBlog.slnx` çalıştırarak derlemenin başarılı olduğunu doğrula; hata varsa düzelt ve tekrar dene (bu adım için ayrı onay gerekmez, sadece sonucu raporla).

Her adımda: yalnızca o adıma ait diff'i/kod bloğunu göster, "onaylıyor musun?" diye sor, onay gelmeden bir sonraki adıma geçme. Kullanıcı bir adımda değişiklik isterse, o adımı revize edip tekrar onaya sun.

## Mimari ve Konvansiyon Kontrol Listesi (her adımda uygulanır)

- **Kural: `AppDbContext` asla doğrudan bir endpoint'e enjekte edilmez** — endpoint yalnızca Service bağımlılığı alır.
- Namespace'ler: `DevBlog.Api.Endpoints` / `.Services` / `.Repositories` / `.Models` — mevcut dosyalardaki düzene birebir uy.
- Endpoint sınıfı zaten varsa (`PostsEndpoint`, `CommentsEndpoint`, `AuthEndpoint`) yeni route'u o dosyadaki `Map` metoduna ekle; kaynak tamamen yeniyse `<Özellik>Endpoint` adında yeni statik sınıf + `Endpoints/<Özellik>Endpoint.cs` oluştur ve `Program.cs`'in sonuna `<Özellik>Endpoint.Map(app);` satırını ekle (bu da ayrı bir onaylı adımdır).
- Request/Response DTO'ları `record`, endpoint dosyasının altında tanımlanır — ayrı dosyaya çıkarılmaz.
- Response DTO'su **`Response` ile bitmeli**, anonim `new {}` kullanılmaz (mevcut kodda görülen bir borç bu skill ile tekrar üretilmez).
- Property'ler PascalCase, `Nullable` etkin, varsayılanlar `= ""`/`= null!`.

## Güvenlik Kontrol Listesi (planlama sırasında sorulur, koda otomatik yansıtılmaz)

- Bu endpoint içerik oluşturuyor/değiştiriyor/siliyorsa `.RequireAuthorization()` gerekip gerekmediğini netleştir.
- Minimal input validation (uzunluk/null kontrolü) planına dahil et; repo genelinde bir validation filter/middleware **kurmaya kalkma** — bu, CLAUDE.md'de ayrı bir hedef olarak tanımlı, kapsam dışı bir refactor'dür, kullanıcı özellikle istemedikçe yapılmaz.
- Yeni endpoint kimlik doğrulaması gerektirmeyen bir yazma endpoint'iyse (ikinci bir "misafir yazma" endpoint'i gibi), rate limiting'in şu an repo genelinde hiç olmadığını (bilinen borç) kullanıcıya hatırlat, ama kurmaya kalkma — kapsam dışı.

## Guardrails

- Plan onaylanmadan hiçbir dosya oluşturulmaz/değiştirilmez.
- Her uygulama adımı kendi onayını gerektirir — adımları birleştirip toplu uygulama yapılmaz.
- Migration içeren adımlarda `ef-migration-guard` skill'indeki kurallar (non-nullable/veri kaybı onayı) atlanmaz.
- Bu skill kapsamında repo genelindeki bilinen borçlar (validation altyapısı, rate limiting, security header, CORS, global exception handler vb.) **düzeltilmez** — sadece yeni eklenen endpoint'in kendisi hedef mimariye ve güvenlik pratiklerine uygun yazılır.
- Yeni endpoint, aynı dosyadaki komşu (borçlu) endpoint'lerin stilini taklit etmez (ör. "zaten `GET /posts/{slug}` `AppDbContext` kullanıyor, ben de kullanayım" gibi bir gerekçe geçersizdir) — hedef mimari her zaman önceliklidir.
