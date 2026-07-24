---
name: seo-settings
description: DevBlog Starter'a özel SEO/GEO/AEO kod-inceleme kontrol listesi — Angular route eklendiğinde/değiştiğinde (`app.routes.ts`), `pages/` altına yeni bir sayfa component'i eklendiğinde, `index.html` değiştiğinde veya post başlığı/etiket/yorum render mantığı değiştiğinde tetiklenir. Genel amaçlı canlı-URL denetleyen seo-settings audit skill'inin bu repo için özelleştirilmiş versiyonudur — bir domain'i fetch edip rapor üretmez, bu repodaki kod değişikliğini commit edilmeden önce denetler.
---

# DevBlog SEO/GEO/AEO Guard

Bu skill, DevBlog Starter'ın Angular frontend'inde (`devblog-ui`) yapılan route/sayfa değişikliklerini SEO açısından denetler. Genel `seo-settings` audit skill'inden farkı: bu, canlı bir siteyi WebFetch ile taramaz ve DOCX/PDF rapor üretmez — **kod değişikliğini, commit edilmeden önce**, mevcut dosyalar üzerinden kontrol eder.

## Ne Zaman Tetiklenir

- `devblog-ui/src/app/app.routes.ts` içine yeni bir route eklendiğinde veya mevcut bir route değiştiğinde.
- `devblog-ui/src/app/pages/` altına yeni bir component eklendiğinde (yeni sayfa).
- `devblog-ui/src/index.html` değiştiğinde.
- Post başlığı, etiket (`Tags`), veya yorum render mantığını etkileyen herhangi bir template/component değişikliğinde (`post-list`, `post-detail`, `comment-list` component'leri).

## Repo Bağlamı (neden bu kontroller önemli)

- Bu bir **Angular standalone SPA**'dır, sunucu taraflı render (SSR/Angular Universal) veya prerendering **yok** (`angular.json`'da `@angular/ssr` yapılandırması yok). Yani arama motoru botları içeriği görmek için JavaScript çalıştırmak zorunda — bu yapısal bir SEO kısıtıdır, bu skill kapsamında "düzeltilecek" bir şey değil ama her yeni sayfa eklenirken hatırlanmalı.
- `index.html` şu an tüm route'lar için **statik ve tek** `<title>DevBlog</title>` içeriyor; route bazlı `<title>`/`<meta description>` ayarlayan bir mekanizma (Angular `Title`/`Meta` servisleri) **yok**. Bu bilinen bir boşluktur.
- `robots.txt` ve `sitemap.xml` repoda **yok**.
- Post modelinde SEO'ya doğrudan katkı sağlayabilecek alanlar zaten mevcut: `Post.Title`, `Post.Slug`, `Post.Tags`, `Post.PublishedAt` (bkz. `src/DevBlog.Api/Models/Post.cs`). Backend tarafında `POST /posts` içinde **slug benzersizliği doğrulanmıyor** (CLAUDE.md → Mimari Kararlar → Bilinen Borçlar) — aynı slug'la iki post oluşursa `/posts/:slug` route'unda çakışan/duplicate URL riski oluşur; SEO açısından da önemlidir. Bu skill sırasında fark edilirse kullanıcıya hatırlatılır, ama kendiliğinden düzeltilmez (kapsam dışı refactor).
- Yorumlar (`Comment.AuthorName`/`Body`) misafir kullanıcılar tarafından girilen serbest metindir (bkz. CLAUDE.md → Güvenlik Gereksinimleri → Authentication & Authorization). SEO açısından: sayfaya organik/uzun-kuyruk anahtar kelime zenginliği katabilir (özellikle GEO/AEO için soru-cevap benzeri içerik değerlidir). Ancak render tarafında **`innerHTML`/`DomSanitizer` kullanılmıyor** (mevcut güvenli desen, CLAUDE.md → Frontend → giriş paragrafı) — yorum içeriği düz metin olarak basılıyor. Bu güvenli deseni SEO gerekçesiyle bozacak hiçbir öneri (yorum içeriğini zengin HTML olarak render etmek gibi) yapılmaz.

## Kontrol Listesi

Route/sayfa değişikliği tespit edildiğinde aşağıdakiler sırayla kontrol edilir; eksik olanlar **düzeltilmez, kullanıcıya rapor edilir** (kapsam dışı refactor kuralına uyarak) — kullanıcı açıkça "düzelt/ekle" demeden koda dokunulmaz:

1. **Sayfa başlığı (`<title>`) ve meta description.**
   - Yeni/değişen route bir içerik sayfasıysa (`post-detail` gibi), o component Angular'ın `Title` ve `Meta` servislerini (`@angular/platform-browser`) kullanarak sayfaya özel `<title>` ve `<meta name="description">` set ediyor mu?
   - `post-detail` için başlık idealde `Post.Title` içermeli, açıklama `Post.Content`'ten kısa bir özet olmalı — hardcoded "DevBlog" başlığı tüm sayfalarda aynı kalıyorsa bunu eksik olarak işaretle.

2. **Canonical URL.**
   - Sayfa `<link rel="canonical">` ekliyor mu (özellikle `/posts/:slug` gibi parametrik route'larda, olası query string/trailing slash varyasyonlarına karşı)? SPA'da bu genelde component içinde `Meta`/`DOCUMENT` enjeksiyonuyla manuel eklenir; yoksa eksik olarak işaretle.

3. **Yapısal veri (structured data / GEO-AEO).**
   - `post-detail` sayfası `Post` için `schema.org/BlogPosting` (veya `Article`) JSON-LD bloğu içeriyor mu? Var olan alanlar (`Title`, `PublishedAt`, `Author.Name`, `Tags`) doğrudan haritalanabilir — bunların eksik olması AI destekli arama motorları (Perplexity, ChatGPT Search, Gemini) ve featured snippet/answer engine görünürlüğünü zayıflatır.
   - `post-list` sayfasında liste görünümü için `ItemList` şeması düşünülebilir ama zorunlu değildir; sadece öneri olarak belirt.

4. **Semantic HTML ve başlık hiyerarşisi.**
   - Post başlığı gerçek bir `<h1>` mi (component template'inde kontrol et), etiketler (`Tags`) anlamlı bir eleman (örn. `<ul>`/`<a>` listesi) içinde mi render ediliyor, yoksa düz metin mi?
   - Yorumlar `<article>`/`<section>` gibi semantik bir kapsayıcı içinde mi, yoksa sade `<div>` yığını mı?

5. **Route/URL yapısı.**
   - Yeni route insan-okur, kebab-case, anlamlı bir path segmenti kullanıyor mu (mevcut `posts/:slug` deseniyle tutarlı)? Anlamsız ID tabanlı path'lerden (`/posts/42` gibi) kaçınılmalı — repo zaten slug tabanlı, bu deseni bozacak bir route önerilmemeli.
   - Slug'ın backend'de benzersizliği garanti edilmiyor (bilinen borç, bkz. yukarıdaki Repo Bağlamı) — bu skill sırasında slug çakışması riski fark edilirse kullanıcıya hatırlatılır, ama backend validasyonu bu skill kapsamında kendiliğinden eklenmez.

6. **`index.html` seviyesi ayarlar.**
   - `lang="en"` içerik gerçekten İngilizce mi (repo Türkçe/İngilizce karışık olabilir) — tutarsızsa belirt.
   - Yeni eklenen bir `<meta>`/`<link>` etiketi varsa, CSP ile olası çakışmayı kontrol et (bkz. CLAUDE.md → Frontend Güvenlik Gereksinimleri → Content Security Policy bilinen borcu) — ileride CSP eklenirse `og:image` gibi harici kaynaklara referans veren meta etiketlerin kaynak kısıtlarıyla çakışmadığından emin ol.

7. **robots.txt / sitemap.xml.**
   - Bunlar repoda yok; yeni bir route eklenmesi bu boşluğu büyütür (örn. yeni bir "gizli" admin sayfası eklenip yanlışlıkla indekslenebilir hale gelmesi). Route değişikliği bir admin/iç sayfa ekliyorsa (login sonrası panel gibi), bunun `robots.txt`'te (varsa/eklenecekse) disallow edilip edilmeyeceği kullanıcıya sorulur.

## Raporlama Formatı

Kontrol tamamlandığında kısa bir liste halinde sun, DOCX/PDF üretmeden, doğrudan sohbette:
- ✅ Zaten karşılanan maddeler (varsa).
- ⚠️ Eksik/risk taşıyan maddeler — her biri için **hangi dosya/component'te** ve **neden önemli olduğu** (SEO/GEO/AEO açısından) tek cümleyle belirtilir.
- Kullanıcı onayı olmadan bu eksiklikler için kod değişikliği yapılmaz; sadece istenirse uygulanır.

## Guardrails

- Bu skill bir **kod inceleme kontrol listesidir**; genel `seo-settings` audit akışının canlı URL fetch etme, DOCX/PDF rapor üretme veya skor tablosu sunma adımlarını (WebFetch, `docx`/`soffice` script'leri, cover page tasarımı vb.) **kullanmaz** — bunlar bu repoda anlamsızdır çünkü denetlenen şey bir kod değişikliği, canlı bir domain değil.
- CLAUDE.md → Mimari Kararlar / Bilinen Borçlar ile çelişen kapsam dışı refactor (SSR ekleme, CSP kurma, slug validasyonu ekleme gibi) kullanıcıyla konuşulmadan yapılmaz — bu maddeler sadece **flag edilir**.
- Yorum render güvenliği (bkz. CLAUDE.md → Frontend Güvenlik Gereksinimleri) SEO gerekçesiyle asla gevşetilmez — `innerHTML`/`DomSanitizer` önerilmez.
