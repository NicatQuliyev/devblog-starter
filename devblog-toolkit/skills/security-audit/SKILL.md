---
name: security-audit
description: DevBlog Starter'a özel, uçtan uca veya tek bir endpoint/dosya hedefli OWASP tabanlı güvenlik taraması — backend (.NET Minimal API) ve frontend (Angular) için. Kullanıcı "güvenlik taraması yap", "şu endpoint'i güvenlik açısından incele", "OWASP kontrolü yap" gibi bir istekte bulunduğunda tetiklenir. Sadece bekleyen bir diff'i değil, istenen kapsamdaki (tüm repo veya belirtilen endpoint) mevcut kodu tarar; bulguları önceliklendirilmiş bir raporla sunar, onay almadan kod değiştirmez. Bu raporu security-reports klasörü altında manalı bir md dosyasına yazar.
---

# DevBlog Güvenlik Tarama Skill'i

Bu skill, DevBlog Starter için OWASP Top 10 (2021) temelli, backend ve frontend'i kapsayan, isteğe göre uçtan uca ya da tek bir endpoint/dosya hedefli güvenlik taraması yapar. Genel `security-review` skill'inden farkı: o sadece mevcut branch'teki bekleyen değişiklikleri inceler; bu skill **tüm mevcut kod tabanını veya açıkça belirtilen bir kapsamı**, git diff'ten bağımsız olarak tarar.

## Ne Zaman Tetiklenir

- "Güvenlik taraması yap", "OWASP kontrolü yap", "şu endpoint'i güvenlik açısından incele" gibi açık bir istekte.
- Kullanıcı belirli bir endpoint/dosya adı verirse (örn. "CommentsEndpoint'i tara", "/auth/login'i incele") — bu durumda **tek-endpoint modu** çalışır.
- Kapsam belirtilmezse — **tam repo modu** çalışır (bkz. Kapsam Modları).

## Kapsam Modları

### 1. Tam Repo Modu (varsayılan)
Aşağıdaki "Kontrol Listesi" bölümündeki tüm maddeler, backend (`src/DevBlog.Api/`) ve frontend (`devblog-ui/src/`) için baştan sona taranır.

### 2. Tek Endpoint/Dosya Modu
Kullanıcı belirli bir endpoint veya dosya belirttiğinde:
- İlgili endpoint dosyası (`Endpoints/*.cs`) derinlemesine incelenir.
- **O endpoint'i çağıran frontend tarafı da otomatik olarak kapsama dahil edilir** — ilgili `*.service.ts` metodu ve onu kullanan component (örn. `CommentsEndpoint` → `PostService.addComment` → `post-detail.component.ts`). Amaç, backend'de doğru olan bir kontrolün frontend'de yanlış/eksik kullanılmadığından emin olmak (örn. token'ın doğru eklenip eklenmediği, hata response'unun nasıl handle edildiği).
- Kapsam dışına çıkan genel bulgular (örn. CORS, global middleware) yalnızca ilgiliyse ve tek cümlelik bir not olarak eklenir; tam bir tam-repo taramasına genişletilmez.

## Repo Bağlamı (taramadan önce bilinmesi gerekenler)

- CLAUDE.md → Güvenlik Gereksinimleri ve Mimari Kararlar → Bilinen Borçlar bölümleri, bu repodaki **bilinçli, henüz çözülmemiş** güvenlik eksiklerini zaten listeliyor (base64 "hashing", hardcoded JWT secret, CORS wildcard, input validation yok, rate limiting yok, security header yok, global exception handler yok, frontend route guard yok, CSP yok, token localStorage'da, 401 global handling yok, dependency audit script'i yok).
- Bu skill bu maddeleri **her taramada eksiksiz tekrar listeler** (kullanıcı tercihi) — "zaten bilinen borç" etiketiyle birlikte, çünkü CLAUDE.md zamanla güncel kalmayabilir (örn. slug benzersizliği borcu koddan kontrol edildiğinde artık gerçekte karşılanıyor olabilir — bkz. Doğrulama Kuralı).
- **Doğrulama Kuralı:** CLAUDE.md'deki bir "Bilinen Borç" maddesini olduğu gibi kopyalama — taramadan önce ilgili kodu gerçekten oku ve borcun hâlâ geçerli olup olmadığını doğrula. Kod CLAUDE.md'den farklıysa (borç çözülmüş veya yeni bir sorun eklenmiş), bu farkı raporda açıkça belirt.
- `POST /posts/{slug}/comments` **kasıtlı olarak anonim** bir endpoint'tir (CLAUDE.md → Authentication & Authorization) — bunu "auth eksik" diye zafiyet olarak raporlama; bunun yerine input validation/rate limiting açısından incele.

## Kontrol Listesi

### A. Backend — OWASP Top 10 (2021) Eşlemesi

- **A01 Broken Access Control:** `.RequireAuthorization()` kullanımı doğru endpoint'lerde mi? Role claim'i (`Role`) tanımlı ama hiç kullanılmıyor — herhangi bir yerde rol kontrolü gerekiyor mu (örn. ileride moderasyon eklenirse)? IDOR riski var mı (örn. post/comment ID'leri üzerinden başkasının kaynağına erişim)?
- **A02 Cryptographic Failures:** Şifre base64 ile "encode" ediliyor, gerçek hashing yok (`DataSeeder.cs`, `AuthEndpoint.cs`) — kritik, her taramada tekrar vurgulanır. JWT signing secret hardcoded ve iki dosyada senkron tutuluyor (`Program.cs`, `AuthEndpoint.cs`).
- **A03 Injection:** EF Core LINQ sorguları parametrize mi (raw SQL/string concatenation var mı)? Kullanıcı girdisi (`CreateCommentRequest.AuthorName/Body`, `CreatePostRequest`) doğrudan sorgularda kullanılıyor mu?
- **A04 Insecure Design:** Input validation mekanizması var mı (DataAnnotations/FluentValidation/filter)? Rate limiting var mı (özellikle `/auth/login` ve `POST /posts/{slug}/comments`)? Slug benzersizliği gerçekten sağlanıyor mu (kodu kontrol et, CLAUDE.md'ye güvenme).
- **A05 Security Misconfiguration:** CORS politikası (`AllowAnyOrigin/AllowAnyMethod/AllowAnyHeader` hâlâ geçerli mi?). Security header middleware var mı (`X-Content-Type-Options`, `X-Frame-Options`, CSP, HSTS)? Development ortamı hata detaylarının production'a sızma riski.
- **A06 Vulnerable and Outdated Components:** `dotnet list package --vulnerable --include-transitive` ve `npm audit` çalıştırılır (bkz. Dependency Taraması). Dependabot/audit script yokluğu ayrı not edilir.
- **A07 Identification and Authentication Failures:** JWT derinlemesine kontrol (bkz. B bölümü). Brute-force koruması (rate limiting) yok mu? Token'ın sunucu tarafında iptal/revoke mekanizması var mı (muhtemelen yok — stateless JWT, ama bunu açıkça belirt).
- **A08 Software and Data Integrity Failures:** CI/CD pipeline'ı yok (placeholder), imzasız/doğrulanmamış bağımlılık kurulum adımı var mı kontrol et.
- **A09 Security Logging and Monitoring Failures:** Auth başarısız denemeleri, yetkisiz erişim denemeleri loglanıyor mu? Global exception handler yokluğu nedeniyle hata izleme merkezi bir yerde toplanmıyor mu?
- **A10 Server-Side Request Forgery (SSRF):** Uygulamanın kullanıcı girdisine dayalı dışarıya HTTP isteği attığı bir yer var mı (şu an muhtemelen yok, ama endpoint modunda hedeflenen endpoint'te böyle bir davranış varsa özellikle kontrol et).

### B. JWT Derinlemesine Kontrol

- Token doğrulaması `ValidateIssuer`/`ValidateAudience`/`ValidateLifetime` parametrelerini açıkça set ediyor mu, yoksa varsayılanlara mı güveniliyor (`Program.cs`'teki `TokenValidationParameters`'ı oku)?
- İmzalama algoritması (`SecurityAlgorithms.HmacSha256` vb.) sabit mi, yoksa token header'ından mı okunuyor (algorithm confusion / `alg: none` riski)?
- Token'ın `exp` claim'i var mı, süresi makul mü (çok uzun ömürlü token brute-force/çalınma riskini büyütür)?
- Token revocation/blacklist mekanizması yok — bu, stateless JWT'nin doğal bir kısıtı; "düzeltilmesi gereken bir hata" gibi değil, bilinen bir mimari trade-off olarak raporla.

### C. Secrets Taraması

- Sadece bilinen JWT secret ile sınırlı kalma — repo genelinde `grep`/`Grep` ile olası hardcoded API key, password, connection string, private key deseni (`password\s*=`, `apikey`, `secret`, `BEGIN PRIVATE KEY`, `Data Source=.*Password=` gibi) tara.
- `appsettings*.json`, `.env` (varsa), `launchSettings.json` içinde açık metin secret var mı kontrol et.
- Bulunan her secret için: dosya/satır, ne kadar kritik olduğu (örn. sadece local SQLite dosya yolu mu, yoksa gerçek bir kimlik bilgisi mi) belirtilir — yanlış pozitifleri filtrelemeye özen göster.

### D. Frontend Güvenlik (Angular)

- Route guard eksikliği (`*.guard.ts` yok, `canActivate` kullanılmıyor) — CLAUDE.md'de zaten borç, doğrula ve tekrar raporla.
- CSP meta etiketi/header yokluğu — doğrula ve raporla.
- Token expiry kontrolü ve global 401/403 handling eksikliği (`auth.service.ts`, `authInterceptor`) — doğrula ve raporla.
- **Ek kontroller (standart CLAUDE.md listesinin ötesinde):**
  - `bypassSecurityTrustHtml`, `DomSanitizer`, `[innerHTML]` kullanımı var mı (repo genelinde grep) — şu an yok, bu iyi durumun bozulmadığını doğrula.
  - Production build çıktısında (`ng build` sonrası `dist/`) source map dosyaları (`.map`) üretiliyor mu ve deploy'a dahil ediliyor mu (`angular.json` → `sourceMap` ayarı) — iç kaynak kodunun sızmasına yol açabilir.
  - `environment.ts`/`environment.prod.ts` içinde secret/API key gibi hassas bir değer var mı.
  - Üçüncü parti script/CDN referansı var mı (index.html, component'ler) — varsa entegrite kontrolü (SRI) yapılıp yapılmadığı.

### E. Dependency Taraması

- Backend: `dotnet list package --vulnerable --include-transitive --project src/DevBlog.Api/DevBlog.Api.csproj`
- Frontend: `npm audit` (`devblog-ui/` içinde) — mevcut `package.json`'da audit script'i yok (bilinen borç), bu yüzden doğrudan `npm audit` komutu çalıştırılır, script eklenmesi ayrı bir öneri olarak sunulur.
- Çıktıdaki her "High"/"Critical" bulgu ayrı satırda raporlanır; "Low"/"Moderate" olanlar toplu özet olarak geçilir.

## Süreç

1. Kapsamı belirle (tam repo mu, belirtilen endpoint mi) ve tek-endpoint modundaysa ilgili frontend çağrısını da tespit et.
2. İlgili dosyaları oku (Grep/Read ile) — varsayımda bulunma, her bulguyu gerçek kod satırıyla doğrula.
3. Dependency taramasını çalıştır (Bash: `dotnet list package --vulnerable`, `npm audit`).
4. Bulguları önceliklendir: **Kritik / Yüksek / Orta / Düşük**, her biri için OWASP kategorisi (varsa), dosya/satır, somut istismar senaryosu, ve önerilen düzeltme.
5. Raporu chat'te yapılandırılmış markdown olarak sun (bkz. Raporlama Formatı).
6. **Raporu her zaman `security-reports/` klasörüne bir `.md` dosyası olarak kaydet** (bkz. Rapor Arşivleme) — bu adım opsiyonel değildir, chat'te göstermekle birlikte her taramada otomatik yapılır.
7. Kullanıcı bir veya birden fazla bulguyu düzeltmemi isterse, **sadece o zaman** ilgili dosyaları değiştir — hiçbir düzeltme otomatik/onaysız uygulanmaz.

## Rapor Arşivleme (zorunlu)

Her tarama sonunda, kapsamı ne olursa olsun (tam repo veya tek endpoint), rapor **repo kökündeki `security-reports/` klasörüne** bir markdown dosyası olarak kaydedilir. Klasör yoksa oluşturulur.

- **Dosya adı:** `YYYY-MM-DD-<kapsam>.md`
  - Tam repo taraması: `YYYY-MM-DD-full-repo.md`
  - Tek endpoint/dosya taraması: `YYYY-MM-DD-<endpoint-adı-kebab-case>.md` (örn. `2026-07-24-comments-endpoint.md`)
  - Aynı gün içinde aynı kapsamda ikinci bir tarama yapılırsa, dosya üzerine yazılmaz — sonuna `-2`, `-3` gibi bir sıra numarası eklenir (örn. `2026-07-24-full-repo-2.md`).
- **İçerik:** Chat'e sunulan raporla birebir aynı yapı (Kritik/Yüksek/Orta/Düşük/Dependency/Bilinen Borçlar), başına şu üstbilgi eklenir:
  ```
  # Güvenlik Taraması — [Tam Repo / <Endpoint Adı>]

  **Tarih:** YYYY-MM-DD
  **Kapsam:** <tam repo / endpoint ve dahil edilen frontend dosyaları>
  **Skill:** `security-audit`
  ```
- Dosya içindeki dosya referansları (`dosya:satır`) `security-reports/` klasörüne göre **göreli** yollarla verilir (örn. `../src/DevBlog.Api/Program.cs#L30`), böylece linkler repo kökünden değil, rapor dosyasının bulunduğu yerden doğru şekilde çalışır.
- Kaydetme işlemi tamamlandıktan sonra kullanıcıya raporun hangi dosyaya kaydedildiği tek cümleyle bildirilir (örn. "Rapor `security-reports/2026-07-24-full-repo.md` olarak kaydedildi.").
- `security-reports/` klasörü zamanla geçmiş taramaların bir arşivi haline gelir — eski raporlar silinmez veya üzerine yazılmaz, sadece yeni dosyalar eklenir. Bu, zaman içindeki güvenlik duruşu değişimini (yeni bulgu mu eklendi, eski bulgu mu çözüldü) karşılaştırmalı olarak izlemeyi sağlar.

## Raporlama Formatı

```
## Güvenlik Taraması — [Tam Repo / <Endpoint Adı>]

### 🔴 Kritik
- [OWASP Kategorisi] <bulgu> — `dosya:satır` — <neden kritik, somut senaryo> — Öneri: <...>

### 🟠 Yüksek
...

### 🟡 Orta
...

### 🟢 Düşük / Bilgilendirme
...

### 📦 Dependency Taraması Sonucu
<dotnet list package --vulnerable ve npm audit özetleri>

### ℹ️ Zaten Bilinen Borçlar (CLAUDE.md ile teyit edildi)
- <madde> — durum: hâlâ geçerli / **artık koddan farklı, CLAUDE.md güncel değil**
```

Rapor sonunda: "Hangi bulguyu düzeltmemi istersin?" şeklinde açık bir soru ile kapat — onay olmadan hiçbir dosyaya dokunulmaz.

## Guardrails

- Hiçbir bulgu, kullanıcı açıkça "düzelt" demeden koda uygulanmaz (bu repodaki diğer skill'lerle tutarlı davranış).
- `POST /posts/{slug}/comments` endpoint'inin anonim olması bir zafiyet olarak raporlanmaz — bu CLAUDE.md'de belgelenmiş, bilinçli bir tasarım kararıdır.
- JWT'nin stateless olması (revocation mekanizması yokluğu) "kritik bir hata" gibi sunulmaz; mimari bir trade-off olarak, iyileştirme önerisiyle birlikte nötr şekilde raporlanır.
- Yanlış pozitif secrets taraması sonuçları (örn. SQLite dosya yolu, test/örnek veriler) gerçek kimlik bilgisi gibi sunulmaz — şüpheliyse "muhtemelen zararsız ama doğrulanmalı" notu eklenir.
- Bu skill CI/CD pipeline'ı kurmaz, güvenlik açığı kütüphanelerini otomatik güncellemez — sadece tarar ve raporlar.
