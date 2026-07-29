# VoyageAI Embedding Integration for DevBlog.McpServer

## Amaç

`src/DevBlog.McpServer` (stdio tabanlı .NET MCP sunucusu) içine VoyageAI embedding entegrasyonu eklemek: mevcut post verilerini vektörleyip aynı `devblog.db` SQLite dosyasına yazmak, ve bu vektörleri kullanan bir semantik arama tool'u sunmak.

## Kapsam

- Postları VoyageAI ile vektörleyip SQLite'a yazan bir MCP tool'u (`vectorize_posts`).
- Bu vektörleri kullanarak sorgu metnine en yakın postları döndüren bir MCP tool'u (`search_posts_semantic`).
- Sadece `src/DevBlog.McpServer` etkilenir; `src/DevBlog.Api`'ye (EF Core modeli, migration'lar) dokunulmaz.

## Mimari

### 1. `VoyageAiClient.cs` (yeni dosya)

- Typed `HttpClient` (`builder.Services.AddHttpClient<VoyageAiClient>()`, base address `https://api.voyageai.com/v1/`).
- `VOYAGE_API_KEY` ortam değişkeninden okunur (constructor'da `Environment.GetEnvironmentVariable`), `Authorization: Bearer <key>` header'ı olarak eklenir. Key yoksa açıklayıcı bir exception fırlatılır.
- Tek public metod:
  ```csharp
  Task<List<float[]>> EmbedAsync(IReadOnlyList<string> texts, string inputType, CancellationToken ct)
  ```
  `POST /embeddings` gövdesi: `{ "model": "voyage-3.5-lite", "input": [...texts], "input_type": inputType }`. `inputType` değeri postları vektörlerken `"document"`, arama sorgusu vektörlenirken `"query"`.
- Model adı sabit: `voyage-3.5-lite`.

### 2. `EmbeddingTools.cs` (yeni dosya, `[McpServerToolType]`)

Mevcut `PostTools.cs` deseni izlenir: raw `SqliteConnection` doğrudan tool metodunda, ayrı bir repository katmanı yok (McpServer, DevBlog.Api'nin hedef Endpoint→Service→Repository mimarisine tabi değildir).

#### `vectorize_posts`

1. `Posts` tablosundan tüm postları (`Id, Title, Content`) okur.
2. Her post için `SHA256(Title + "\n\n" + Content)` hesaplanır (hex string).
3. `PostEmbeddings` tablosunda `PostId` için kayıt yoksa veya `ContentHash` değişmişse, o post "işlenecekler" listesine eklenir.
4. İşlenecek postların metinleri tek bir `VoyageAiClient.EmbedAsync(texts, "document", ct)` çağrısında batch olarak gönderilir.
5. Dönen her `float[]` vektör `byte[]`'e paketlenir (`Buffer.BlockCopy`) ve `PostEmbeddings` tablosuna upsert edilir (`PostId, Model, ContentHash, Embedding, Dimensions, CreatedAt`).
6. Dönüş: `{ total_posts, embedded, skipped_unchanged, model }` içeren bir `Dictionary<string, object?>`.
7. `VOYAGE_API_KEY` eksikse veya VoyageAI çağrısı hata dönerse, `PostTools.GetPostBySlug`'daki gibi `CallToolResult { IsError = true, Content = [...] }` döndürülür (exception fırlatılmaz).

#### `search_posts_semantic`

1. Parametreler: `query` (string, zorunlu), `limit` (int, varsayılan 5).
2. `VoyageAiClient.EmbedAsync([query], "query", ct)` ile sorgu vektörlenir.
3. `PostEmbeddings` tablosu `Posts` ile `PostId` üzerinden join edilip tüm satırlar (`Slug, Title, Embedding`) belleğe okunur.
4. Her satır için kosinüs benzerliği hesaplanır (`float[]` unpack + dot product / norm).
5. Benzerliğe göre azalan sırada sıralanır, `limit` kadarı alınır.
6. Dönüş: `List<Dictionary<string, object?>>`, her biri `{ slug, title, score }`.
7. `PostEmbeddings` tablosu boşsa (hiç vektörleme yapılmamışsa) açıklayıcı bir `CallToolResult` hata mesajı döner ("Önce vectorize_posts çalıştırılmalı.").

### 3. `PostEmbeddings` tablosu

`vectorize_posts` ilk çağrıldığında `CREATE TABLE IF NOT EXISTS` ile oluşturulur (migration yok, McpServer zaten EF Core kullanmıyor):

```sql
CREATE TABLE IF NOT EXISTS PostEmbeddings (
    PostId      INTEGER PRIMARY KEY,
    Model       TEXT NOT NULL,
    ContentHash TEXT NOT NULL,
    Embedding   BLOB NOT NULL,
    Dimensions  INTEGER NOT NULL,
    CreatedAt   TEXT NOT NULL,
    FOREIGN KEY (PostId) REFERENCES Posts(Id)
);
```

`SchemaResources.cs` içindeki `devblog://schema` metnine de bu tablo eklenir (kaynağın güncel kalması için).

### 4. `Program.cs` değişikliği

- `builder.Services.AddHttpClient<VoyageAiClient>(...)` eklenir (base address ayarı ile).
- Mevcut `WithToolsFromAssembly()` zaten yeni `[McpServerToolType]` sınıfını otomatik keşfedecek, ek kayıt gerekmez.

### 5. `DevBlog.McpServer.csproj`

- `Microsoft.Extensions.Http` paket referansı eklenir (`AddHttpClient<T>()` extension'ı için).

### 6. `.mcp.json`

`devblog-data` sunucusuna `env` alanı eklenir:
```json
"env": { "VOYAGE_API_KEY": "${VOYAGE_API_KEY}" }
```
Bu, host ortamındaki `VOYAGE_API_KEY`'in alt process'e geçirilmesini açıkça belgeler.

## Hata Yönetimi

- `VOYAGE_API_KEY` yoksa: her iki tool da `CallToolResult { IsError = true }` döner, exception fırlatılmaz.
- VoyageAI API hata döndürürse (4xx/5xx): `HttpResponseMessage.IsSuccessStatusCode` kontrolü ile yakalanır, hata gövdesi/mesajı `CallToolResult`'a taşınır.
- `search_posts_semantic`, `PostEmbeddings` boşken açıklayıcı hata döner (yukarıda belirtildi).

## Test Stratejisi

Bu depoda henüz otomatik test altyapısı yok (bkz. CLAUDE.md → Test Stratejisi) ve McpServer projesi için de test projesi yok. Bu değişiklik kapsamında yeni bir test altyapısı kurulmayacak; doğrulama, `dotnet build` ile derleme kontrolü ve MCP Inspector veya Claude Code üzerinden manuel tool çağrısı (`vectorize_posts` sonra `search_posts_semantic`) ile yapılacak.

## Kapsam Dışı

- Semantik aramanın frontend'e (Angular) veya DevBlog.Api'ye entegre edilmesi.
- Vektör indeksleme (örn. sqlite-vec, FAISS) — dataset küçük olduğu için in-memory kosinüs benzerliği yeterli.
- Otomatik/zamanlanmış yeniden vektörleme (örn. post oluşturulduğunda otomatik tetikleme) — sadece manuel `vectorize_posts` tool çağrısı.
