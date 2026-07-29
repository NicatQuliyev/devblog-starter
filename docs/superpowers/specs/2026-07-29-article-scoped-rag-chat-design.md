# Makale İçeriğiyle Sınırlı RAG Chat — Backend Tasarımı

## Amaç

`DevBlog.Api`'ye, kullanıcıların blog içeriğiyle sınırlı sorular sorabildiği bir RAG (Retrieval-Augmented Generation) chat endpoint'i eklemek. Retrieval, `DevBlog.McpServer`'ın `vectorize_posts` tool'uyla doldurduğu `PostEmbeddings` tablosu üzerinden yapılır; generation Anthropic Claude API ile, streaming (SSE) olarak.

## Kapsam

- Yeni `POST /chat` endpoint'i (`DevBlog.Api`), tüm blog genelinde RAG retrieval + Claude generation.
- Sadece `DevBlog.Api` etkilenir. `DevBlog.McpServer`'a (mevcut `vectorize_posts`/`search_posts_semantic`) dokunulmaz, `PostEmbeddings` şeması değişmez.
- Frontend entegrasyonu, multi-turn konuşma geçmişi, sunucu tarafı chat session saklama: **kapsam dışı**.

## Mimari

### Bileşenler

```
ChatEndpoint  →  ChatService  →  IPostEmbeddingRepository (raw ADO.NET/Sqlite)
                              →  VoyageAiClient (query embedding)
                              →  AnthropicClient (streaming generation)
```

- **`Endpoints/ChatEndpoint.cs`** — `POST /chat` route. SSE response header'larını (`Content-Type: text/event-stream`) ayarlar, `ChatRequest`'i bind eder, `IChatService.StreamAsync(...)`'in ürettiği `IAsyncEnumerable<ChatStreamEvent>` akışını response body'sine yazar. Auth gerektirmez (misafir). İş mantığı veya sorgu içermez.
- **`Services/IChatService.cs` / `ChatService.cs`** — orkestrasyon:
  1. Kullanıcı sorusunu `VoyageAiClient.EmbedAsync([question], "query")` ile vektörler.
  2. `IPostEmbeddingRepository.GetTopSimilarAsync(queryVector, topK: 3)` ile en alakalı postları bulur.
  3. En yüksek skor eşik değerinin (`0.3`) altındaysa, sistem prompt'una "alakalı içerik bulunamadı" bilgisini ekler (post içerikleri zorla context'e sokulmaz).
  4. Sistem prompt'unu kurar: bulunan post(lar)ın `Title` + `Content`'i + "sadece verilen içeriğe dayanarak cevap ver, kapsam dışıysa bunu belirt" talimatı.
  5. `AnthropicClient.StreamMessageAsync(systemPrompt, question, ct)` çağırır, dönen metin delta'larını `ChatStreamEvent.Delta` olarak yield eder.
  6. Stream bitince `ChatStreamEvent.Sources` (kullanılan post'ların `slug/title/score` listesi) yield edilir.
- **`Repositories/IPostEmbeddingRepository.cs` / `PostEmbeddingRepository.cs`** — raw `Microsoft.Data.Sqlite` ile `PostEmbeddings` tablosunu `Posts` ile join edip okur (aynı SQLite dosyası, `McpServer`'ın yazdığı şemayla uyumlu). Kosinüs benzerliği hesaplayıp azalan sırada `topK` sonucu döner. **Bilinçli istisna:** CLAUDE.md'deki "AppDbContext dışında veri erişimi olamaz" hedef mimarisine uymaz; kullanıcıyla konuşulup onaylanmış bir istisnadır çünkü `PostEmbeddings` tablosu EF Core migration'ları dışında (`McpServer` tarafından raw SQL ile) yönetiliyor.
- **`Infrastructure/VoyageAiClient.cs`** (Api içinde yeni, küçük bir kopya) — `DevBlog.McpServer/VoyageAiClient.cs` ile aynı sözleşme, sadece `EmbedAsync(texts, "query")` ihtiyacı için. İki proje runtime'da birbirine bağlı değil (McpServer stdio process, Api web process), bu yüzden kod paylaşımı yerine küçük bir kopya tercih edildi.
- **`Infrastructure/AnthropicClient.cs`** (yeni) — typed `HttpClient`, `https://api.anthropic.com/v1/messages`'a `stream: true` ile POST atar, SSE response'unu satır satır parse edip metin delta'larını `IAsyncEnumerable<string>` olarak yield eder.

### DTO'lar

- `ChatRequest` (record, `ChatEndpoint.cs` altında): `{ string Question }`
- `ChatStreamEvent` (Services katmanında, discriminated union benzeri: `Delta(string Text)` / `Sources(IReadOnlyList<ChatSource> Sources)` / `Error(string Message)`)
- `ChatSource` (record): `{ string Slug, string Title, double Score }`

## İstek/Yanıt Akışı

**Request:**
```json
POST /chat
{ "question": "Angular signals nedir?" }
```

**Response** (`text/event-stream`):
```
event: delta
data: {"text":"Angular signals, reaktif..."}

event: sources
data: {"sources":[{"slug":"angular-signals-explained","title":"Angular Signals Explained","score":0.59}]}
```

`sources` event'i, tam metin tamamlandıktan sonra stream'in sonunda bir kez gönderilir.

## Config / Secrets

- `DevBlog.Api.csproj`'a `DotNetEnv` paket referansı eklenir.
- `Program.cs` başında `src/DevBlog.Api/.env` yüklenir (`DevBlog.McpServer`'daki desenle tutarlı).
- `.env` içeriği: `VOYAGE_API_KEY=...`, `ANTHROPIC_API_KEY=...`.
- `.gitignore`'a `src/DevBlog.Api/.env` satırı eklenir.
- Her iki client da `Environment.GetEnvironmentVariable(...)` ile okur (McpServer'daki `VoyageAiClient` deseniyle birebir).

## Hata Yönetimi ve Rate Limiting

- `VOYAGE_API_KEY` / `ANTHROPIC_API_KEY` eksikse veya dış servis hata dönerse: stream `event: error` ile bir hata mesajı gönderip kapanır; stack trace veya iç detay sızdırılmaz.
- `PostEmbeddings` tablosu boşsa/yoksa: açıklayıcı bir `error` event'i döner ("Önce postlar vektörlenmeli").
- `POST /chat`'e `Microsoft.AspNetCore.RateLimiting` ile IP başına sabit pencere limiti eklenir (dakikada 10 istek). Bu, projenin genel rate limiting borcunu (bkz. CLAUDE.md) çözmez — sadece bu yeni endpoint'in kendi ihtiyacıdır.

## `PostEmbeddings` Şeması ve Uyumluluk

Api tarafı tabloyu olduğu gibi okur; yeni migration/EF Core modeli eklenmez, tablo oluşturma sorumluluğu `McpServer`'da kalır. Kosinüs benzerliği hesaplama mantığı (`float[]` unpack + dot product/norm) iki proje arasında küçük bir kod tekrarı olarak var olur.

## Test Stratejisi

CLAUDE.md'ye göre backend'de henüz otomatik test altyapısı yok; bu özellik kapsamında yeni bir test projesi kurulmayacak (mevcut borç aynen kalır — ayrı bir karar gerektirir). Doğrulama `dotnet build` + manuel `curl`/Postman ile SSE akışının test edilmesiyle yapılır.

## Kapsam Dışı

- Frontend entegrasyonu (Angular SSE tüketen chat component'i).
- Multi-turn konuşma geçmişi, sunucu tarafı chat session saklama.
- Genel rate limiting borcunun (`/auth/login`, yorumlar) çözülmesi.
