---
name: ef-migration-guard
description: Safety checklist for any EF Core migration work in this repo (adding/removing columns, changing types, renaming, dropping tables/columns) — use whenever a migration is about to be created, reviewed, or applied (`dotnet ef migrations add`, `dotnet ef database update`), before proposing or running it.
---

# EF Core Migration Guard

DevBlog Starter'da migration'lar uygulama açılışında otomatik uygulanıyor (`Program.cs` → `db.Database.Migrate()`), yani hatalı bir migration doğrudan `devblog.db` üzerinde çalışır. Bu skill, bir migration önerilmeden veya uygulanmadan (`dotnet ef database update`) önce izlenecek zorunlu kontrol sürecidir.

## Süreç

1. **Model değişikliğini ve mevcut veriyi analiz et.**
   - Değişikliğin ne olduğunu belirle: yeni sütun, sütun silme, tip değişikliği, rename, tablo silme, unique/not-null constraint ekleme vb.
   - Etkilenen tabloda halihazırda kayıt olup olmadığını kontrol et (bkz. "Devblog'un migration geçmişini listele ve Posts tablosundaki mevcut kayıt sayısını göster" örneğindeki gibi — geçici bir sorgu ile veya mevcut bir yöntemle satır sayısını doğrula). Kayıt sayısı 0 ise riskler ortadan kalkar, ama bunu varsaymadan doğrula.

2. **Non-nullable yeni sütun kontrolü (zorunlu).**
   Eğer eklenen sütun non-nullable (`NOT NULL`, C# tarafında nullable olmayan bir tip, `Nullable` disabled + `= null!` gibi bir varsayılan yoksa) **ve** tabloda önceden kayıt varsa:
   - Migration'ı önermeden önce geliştiriciye şunu açıkça sor: *"Bu sütun non-nullable ve tabloda zaten N kayıt var. Eski kayıtlara `<X>` default değeri atanacak, onaylıyor musunuz?"*
   - `<X>` somut ve açık olmalı (örn. `""`, `0`, `DateTime.UtcNow`, sabit bir string) — "EF Core otomatik bir şey atar" gibi belirsiz bir ifadeyle geçiştirme.
   - Migration kodunda bu default'un nasıl uygulandığını göster (`migrationBuilder.AddColumn<T>(..., defaultValue: X)` veya ayrı bir `UPDATE` adımı).
   - Geliştirici açıkça onaylamadan migration'ı **oluşturma** (`dotnet ef migrations add`) ve kesinlikle **uygulama** (`dotnet ef database update`).

3. **Veri kaybı riski kontrolü (zorunlu).**
   Aşağıdakilerden biri söz konusuysa bu bir veri kaybı riskidir ve geliştirici mutlaka uyarılmalı:
   - Sütun veya tablo silme (`DropColumn`, `DropTable`).
   - Tip daraltma / dönüştürme (örn. `string` → `int`, `nvarchar(max)` → `nvarchar(50)`, mevcut veriyi kesebilecek veya parse hatası verebilecek dönüşümler).
   - Unique index/constraint ekleme (mevcut veride duplicate varsa migration tabloyu kilitleyecek şekilde başarısız olabilir veya sessizce veri reddedebilir).
   - Rename işlemleri (EF Core bazı senaryolarda rename yerine drop+add üretebilir — bu, veriyi sıfırlar).
   - Bu durumların herhangi birinde: riski açıkça yaz (ne kaybolabilir, hangi koşulda), geri dönüşü olmayan bir işlem olduğunu belirt, ve **açık onay almadan `dotnet ef database update` çalıştırma**.

4. **Onay akışı.**
   - Kontrol 2 veya 3'ten herhangi biri tetiklenmişse, migration'ı sadece **önerilmiş** olarak sun (dosya oluşturulabilir/gösterilebilir) ama `dotnet ef database update` komutunu **geliştirici "evet/onaylıyorum" demeden çalıştırma**.
   - Hiçbir risk yoksa (yeni tablo, nullable sütun, veya tabloda hiç kayıt yoksa) bu adımı gerekçesiyle birlikte kısaca belirt ve normal akışa devam et.
   - Onay her migration için ayrı ayrı istenir — önceki bir migration için verilen onay sonraki migration'ları kapsamaz.

## Guardrails

- `dotnet ef database update` asla sessizce, kullanıcı onayı olmadan çalıştırılmaz — bu skill'in kapsamındaki her migration için geçerlidir.
- Riskli bir migration için "muhtemelen sorun olmaz" gibi varsayımlarla onay adımı atlanmaz.
- CLAUDE.md → Mimari Kararlar / Test Stratejisi'ndeki mevcut borçlarla çelişen kapsam dışı refactor (örn. Service/Repository katmanı ekleme) bu skill kapsamında yapılmaz; sadece migration'ın kendisine odaklanılır.
