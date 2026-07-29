using System.ComponentModel;
using ModelContextProtocol.Server;

namespace DevBlog.McpServer;

[McpServerResourceType]
public static class SchemaResources
{
    // Sabit (hardcoded) metin: bu kaynağa erişildiğinde SQLite dosyasına hiçbir sorgu
    // gönderilmez, DevBlog.Api'nin AppDbContext/Models tanımlarından derlenmiş düz metin
    // olduğu gibi döndürülür.
    private const string SchemaText = """
        Tablo: Users
          - Id                 INTEGER  (PK)
          - Username           TEXT
          - PasswordHash       TEXT
          - Role               TEXT

        Tablo: Posts
          - Id                 INTEGER  (PK)
          - Title              TEXT
          - Content            TEXT
          - Slug               TEXT     (UNIQUE)
          - Tags               TEXT
          - PublishedAt        TEXT     (DATETIME, indexli)
          - ReadingTimeMinutes INTEGER
          - AuthorId           INTEGER  (FK -> Users.Id)

        Tablo: Comments
          - Id                 INTEGER  (PK)
          - PostId             INTEGER  (FK -> Posts.Id)
          - AuthorName         TEXT
          - Body               TEXT
          - CreatedAt          TEXT     (DATETIME)

        Tablo: PostLikes
          - Id                 INTEGER  (PK)
          - PostId             INTEGER  (FK -> Posts.Id)
          - IpHash             TEXT
          - CreatedAt          TEXT     (DATETIME)
          - (PostId, IpHash)   UNIQUE

        Tablo: PostEmbeddings
          - PostId             INTEGER  (PK, FK -> Posts.Id)
          - Model              TEXT
          - ContentHash        TEXT
          - Embedding          BLOB     (float32 vektör, paketlenmiş)
          - Dimensions         INTEGER
          - CreatedAt          TEXT     (DATETIME)
        """;

    [McpServerResource(UriTemplate = "devblog://schema", Name = "devblog-schema", MimeType = "text/plain")]
    [Description("DevBlog SQLite veritabanındaki her tabloyu ve kolonlarını düz metin olarak döndürür. Veritabanına sorgu göndermez, sabit (hardcoded) bir metindir.")]
    public static string GetSchema() => SchemaText;
}
