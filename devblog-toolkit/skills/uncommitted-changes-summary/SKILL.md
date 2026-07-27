---
name: uncommitted-changes-summary
description: Commit edilmemiş (staged + unstaged + untracked) değişiklikleri özetler ve olası riskleri işaretler — kullanıcı "değişiklikleri özetle", "neyi commit etmek üzereyim", "riskli bir şey var mı" dediğinde veya bir commit/push öncesi son kontrol istediğinde tetiklenir. Salt okunur bir inceleme yapar, kod değiştirmez, stage/commit etmez.
---

# Uncommitted Changes Summary

Bu skill, çalışma dizinindeki commit edilmemiş tüm değişiklikleri (staged, unstaged, untracked) toplu olarak özetler ve aralarında dikkat gerektiren noktaları işaretler. Salt okunur bir inceleme sürecidir — hiçbir dosyayı değiştirmez, stage etmez veya commit etmez.

## Süreç

1. **Değişiklikleri topla (paralel çalıştırılabilir):**
   - `git status` — staged, unstaged ve untracked dosyaların tam listesi.
   - `git diff` — unstaged değişikliklerin içeriği.
   - `git diff --staged` — staged değişikliklerin içeriği.
   - Untracked dosyalar için: her birinin ne olduğunu anlamak amacıyla ilgili dosyayı oku (büyük/binary dosyalarda tam okuma yerine `git status` çıktısındaki yol ve boyut bilgisiyle yetin).
   - Hiçbir değişiklik yoksa ("nothing to commit, working tree clean") bunu kullanıcıya bildir ve süreci burada bitir.

2. **Değişiklikleri alana göre grupla.**
   Repo yapısına göre mantıklı gruplar kullan (örn. Backend `src/DevBlog.Api`, Frontend `devblog-ui`, EF migration dosyaları `Migrations/`, dokümantasyon `docs/`/`*.md`, konfigürasyon/CI). Her grup için 1-3 cümlelik bir özet: ne değişti, hangi dosyalarda, büyük resimde ne amaca hizmet ediyor (fonksiyon isimleri, endpoint isimleri gibi somut referanslarla, spekülasyon yapmadan).

3. **Riskleri tara ve işaretle.** Aşağıdaki kategorileri diff içeriğinde ve değişen/eklenen dosya yollarında kontrol et:

   - **Sızdırılmış sır/kimlik bilgisi:** API key, token, password, connection string benzeri literal string'ler; `.env`, `appsettings.*.json`, `*secret*`, `*credential*` gibi isimli yeni/değişen dosyalar. Şüpheli bir satır bulunursa dosya adı + satır numarasıyla açıkça işaretle, içeriği olduğu gibi tekrar yazma (maskeleyerek göster).
   - **Migration dosyaları:** `Migrations/` altında yeni/değişen dosya varsa, bunu ayrı bir risk olarak işaretle ve kullanıcıyı `ef-migration-guard` skill'ini çalıştırmaya yönlendir — bu skill migration güvenliğini kendi analiz etmez, sadece varlığını bildirir.
   - **Güvenlik açısından hassas alanlar:** `Program.cs` içinde CORS/JWT/auth middleware değişiklikleri, `AuthEndpoint.cs`, `PasswordHasher` kullanımı, `.RequireAuthorization()` ekleme/kaldırma, güvenlik header'ları. CLAUDE.md → Güvenlik Gereksinimleri'nde listelenen bilinen borçlardan birine dokunuyorsa bunu belirt (örn. "CORS politikası hâlâ AllowAnyOrigin — bu değişiklik bunu düzeltmiyor, bilerek mi kapsam dışı bırakıldı?").
   - **Büyük/kapsamlı diff'ler:** Tek bir dosyada çok sayıda satır değişmişse veya çok sayıda dosya etkilenmişse, bunu ayrı bir madde olarak vurgula (review'da gözden kaçma riski).
   - **Silinen veya iskelet bırakılmış kod:** Yarım bırakılmış implementasyon belirtileri (yeni `// TODO`, boş `catch` blokları, kaldırılmış hata kontrolü, kaldırılmış test).
   - **Binary/beklenmedik dosyalar:** `git status` içinde binary, çok büyük, veya normalde repo'ya girmemesi beklenen dosyalar (`node_modules`, `bin/`, `obj/`, `devblog.db`, IDE ayar dosyaları) — `.gitignore` kapsamı dışında kalmış olabilirler.
   - **Karışık/ilgisiz değişiklikler:** Staged ve unstaged değişiklikler birbiriyle alakasızsa veya tek bir mantıksal değişiklik gibi görünmüyorsa, bunu commit ayrımı açısından not et (ama otomatik bölme yapma).

   Hiçbir risk bulunmazsa bunu açıkça belirt ("belirgin bir risk bulunmadı") — riski olmayan bir maddeyi zorla üretme.

4. **Raporu sun.** Aşağıdaki yapıda, kısa ve taranabilir bir çıktı üret:

   ```
   ## Özet
   <1-2 cümlelik genel bakış: kaç dosya, hangi alanlar etkilendi>

   ## Değişiklikler
   - **<Alan>**: <özet> (`dosya1`, `dosya2`)
   - ...

   ## Riskler
   - ⚠️ **<risk başlığı>** — <dosya:satır>, <ne, neden risk>
   - ...  (veya: "Belirgin bir risk bulunmadı.")

   ## Öneri
   <commit'e hazır mı / önce ne yapılmalı — 1-2 cümle, ör. "migration için ef-migration-guard'ı çalıştır", "secret'ı stage'den çıkar">
   ```

5. Kullanıcı raporu gördükten sonra bir aksiyon isterse (stage etme, commit mesajı yazma, riskli bir dosyayı düzeltme) bunun için ilgili skill'e (`commit-message`, `ef-migration-guard`) veya normal düzenleme akışına geç — bu skill kendi başına stage/commit işlemi yapmaz.

## Guardrails

- Bu skill salt okunurdur: `git add`, `git commit`, `git restore`, `git stash` gibi durum değiştiren hiçbir komut çalıştırılmaz.
- Şüpheli bir secret/credential bulunduğunda tam değeri rapora kopyalama — konumunu belirt ve maskeli göster (örn. `sk-ab12***`), asıl değeri ifşa etme.
- Riskleri abartıp her diff'i "kritik" gibi göstermekten kaçın — CLAUDE.md'de zaten bilinen ve kapsam dışı bırakılmış borçları (ör. CORS `AllowAnyOrigin`, localStorage'da JWT) yeni bir risk gibi sunma; sadece bu değişiklik onları etkiliyorsa veya kötüleştiriyorsa vurgula.
- Migration risk analizinin detayına girme (nullable/veri kaybı kontrolü) — bu `ef-migration-guard` skill'inin kapsamıdır, burada sadece migration dosyası varlığına işaret et.
