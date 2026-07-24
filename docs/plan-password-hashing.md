# Plan: Gerçek Şifre Hashing'i (A02:2021 Cryptographic Failures Düzeltmesi)

> **Durum:** Uygulandı.

## Context

`security-audit` skill'i ile yapılan tam repo güvenlik taramasında (bkz. `security-reports/2026-07-24-full-repo.md`) **Kritik** öncelikli bulgu olarak tespit edildi: şifreler gerçek hashing yerine base64 ile "encode" edilip düz metin gibi karşılaştırılıyordu (`DataSeeder.cs`, `AuthEndpoint.cs`). Base64 şifreleme değil, geri döndürülebilir bir kodlamadır — DB'ye erişimi olan (veya bir SQL injection/backup sızıntısı yaşayan) herkes `Convert.FromBase64String` ile gerçek şifreyi anında geri çevirebiliyordu. Bu, CLAUDE.md → Mimari Kararlar → Bilinen Borçlar'da da ayrıca kayıtlıydı.

Amaç: üçüncü parti bir kriptografi bağımlılığı (BCrypt vb.) eklemeden, Microsoft'un resmi `PasswordHasher<TUser>` sınıfıyla (PBKDF2-HMACSHA256, salted, endüstri standardı) gerçek hashing'e geçmek — hem yeni kullanıcılar için hem de mevcut seed edilmiş admin kullanıcısı için.

**Kullanıcıyla netleştirildi:** Adım adım ilerlendi, her adım tamamlandıktan sonra onay alındı (özellikle mevcut `devblog.db`'deki admin kullanıcısının eski format hash'inin ne olacağı ayrıca soruldu — DB silinip yeniden seed edilmek yerine mevcut satırın hash'i yerinde güncellenmesi tercih edildi).

## Yapılan Değişiklikler

### 1. `src/DevBlog.Api/DevBlog.Api.csproj` — yeni paket

```xml
<PackageReference Include="Microsoft.Extensions.Identity.Core" Version="9.0.0" />
```

`Microsoft.AspNetCore.Identity.PasswordHasher<TUser>` bu pakettedir; tam ASP.NET Core Identity sistemini (kullanıcı store, sign-in yönetimi vb.) kurmaya gerek yoktur, sadece hashing sınıfı kullanılır.

### 2. `src/DevBlog.Api/Program.cs` — DI kaydı

```csharp
using DevBlog.Api.Models;
using Microsoft.AspNetCore.Identity;
// ...
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
```

`AddSingleton` kullanıldı çünkü `PasswordHasher<TUser>` stateless'tır (her çağrıda kendi salt'ını üretir), scoped/transient olmasına gerek yok.

### 3. `src/DevBlog.Api/Data/DataSeeder.cs` — seed sırasında hashing

**Önce:**
```csharp
// TODO: proper hashing needed
var adminPasswordHash = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("admin"));

var admin = new User
{
    Username = "admin",
    PasswordHash = adminPasswordHash,
    Role = "Admin"
};
```

**Sonra:**
```csharp
var admin = new User
{
    Username = "admin",
    Role = "Admin"
};
var hasher = new PasswordHasher<User>();
admin.PasswordHash = hasher.HashPassword(admin, "admin");
```

### 4. `src/DevBlog.Api/Endpoints/AuthEndpoint.cs` — login doğrulaması

**Önce:**
```csharp
app.MapPost("/auth/login", async (LoginRequest req, AppDbContext db) =>
{
    // TODO: proper hashing needed
    var hash = Convert.ToBase64String(Encoding.UTF8.GetBytes(req.Password));
    var user = await db.Users.FirstOrDefaultAsync(u =>
        u.Username == req.Username && u.PasswordHash == hash);

    if (user is null)
        return Results.Unauthorized();
```

**Sonra:**
```csharp
app.MapPost("/auth/login", async (LoginRequest req, AppDbContext db, IPasswordHasher<User> passwordHasher) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);

    if (user is null ||
        passwordHasher.VerifyHashedPassword(user, user.PasswordHash, req.Password) == PasswordVerificationResult.Failed)
        return Results.Unauthorized();
```

Kullanıcı artık şifre karşılaştırması yapılmadan önce yalnızca `Username` ile sorgulanıyor (hash zaten kullanıcıya özel salt içeriyor, sorguya dahil edilmesine gerek yok).

### 5. Mevcut `devblog.db`'deki admin kullanıcısının rehash edilmesi

Format değişince, DB'de zaten var olan admin satırının eski base64 hash'i yeni doğrulamayla eşleşmeyecekti (`VerifyHashedPassword` eski formatı tanımaz, `FormatException` fırlatır). DB'yi silip seed'i sıfırdan çalıştırmak yerine (post/comment verisi de sıfırlanırdı), geçici bir konsol scripti ile yalnızca `Users.PasswordHash` alanı yeni format ile `UPDATE` edildi:

```csharp
var hasher = new PasswordHasher<object>();
var newHash = hasher.HashPassword(new object(), "admin");
// UPDATE Users SET PasswordHash = @newHash WHERE Username = 'admin'
```

`PasswordHasher<TUser>`'ın ürettiği hash formatı `TUser` tipinden bağımsızdır (versiyon byte'ı + algoritma + salt + subkey) — `PasswordHasher<object>` ile üretilen hash, `PasswordHasher<User>.VerifyHashedPassword` ile sorunsuz doğrulanır.

## Kapsam Dışı

- JWT imzalama secret'ının hardcoded olması (`Program.cs`, `AuthEndpoint.cs`) — ayrı bir bilinen borç, bu plana dahil edilmedi.
- Input validation, rate limiting, security header'lar, global exception handler gibi diğer güvenlik bulguları — `security-reports/2026-07-24-full-repo.md`'de ayrıca listelendi, bu plan yalnızca A02 (password hashing) bulgusunu kapsıyor.
- Role-based authorization eksikliği (`Role` claim'i kullanılmıyor) — ayrı bir bilinen borç.

## Doğrulama

1. `dotnet build DevBlog.slnx` — 0 hata, 0 uyarı ile derlendi.
2. API `dotnet run --project src/DevBlog.Api/DevBlog.Api.csproj` ile ayağa kaldırıldı.
3. `POST /auth/login` — `{"username":"admin","password":"admin"}` → `200 OK` + geçerli JWT token döndü.
4. `POST /auth/login` — yanlış şifre (`"yanlisSifre"`) → `401 Unauthorized` döndü.
5. Rehash script'i çalıştırıldıktan sonra `devblog.db`'deki post/comment verilerinin etkilenmediği doğrulandı (yalnızca `Users.PasswordHash` alanı güncellendi).
