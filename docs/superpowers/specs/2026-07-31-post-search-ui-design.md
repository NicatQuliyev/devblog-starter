# Post Search UI — Design

**Tarih:** 2026-07-31
**Durum:** Onaylandı

## Amaç

Backend'de zaten var olan `GET /posts/search?q=<queryString>&page=<page>&pageSize=<pageSize>` endpoint'ini kullanan, frontend'de kendi route'una sahip bir arama sayfası eklemek. Post listesinden bu sayfaya bir giriş noktası sağlamak.

## Kapsam

- Yeni standalone component: `SearchComponent` (`devblog-ui/src/app/pages/search/`)
- Yeni route: `/search` (`app.routes.ts`, lazy `loadComponent`)
- `PostService`'e `searchPosts(q, page, pageSize)` metodu eklenir
- `PostListComponent`'e arama kutusu/giriş noktası eklenir (yalnızca `/search`'e yönlendirir, kendi arama mantığı taşımaz)

Kapsam dışı: arama sonuçlarında beğeni (like) aksiyonu, typeahead/debounce arama, backend'de herhangi bir değişiklik (endpoint zaten mevcut ve kullanılıyor).

## Mimari

Mevcut `PostListComponent` deseni birebir takip edilir: standalone component, `ActivatedRoute.queryParamMap` üzerinden `q`/`page` okunur, `Router.navigate` ile `queryParamsHandling: 'merge'` kullanılarak state URL'de tutulur (paylaşılabilir/geri gidilebilir arama).

```
SearchComponent
  ├─ q, page, pageSize, results, totalPages, loading, errorMessage (state)
  ├─ ngOnInit → queryParamMap.subscribe → input'u q ile senkronize et, q.length >= 2 ise search()
  ├─ onSubmit() → router.navigate(['/search'], { queryParams: { q, page: 1 } })
  ├─ search() → postService.searchPosts(q, page, pageSize).subscribe(...)
  ├─ previousPage()/nextPage() → post-list ile aynı desende page query param günceller
  └─ template: input + "Ara" butonu, sonuç kartları (post-list ile aynı .post-card stili, like butonu yok), pagination, boş/hata durumları
```

### PostService değişikliği

```ts
searchPosts(q: string, page = 1, pageSize = 10) {
  const params = new HttpParams().set('q', q).set('page', page).set('pageSize', pageSize);
  return this.http.get<PagedResult<PostSummary>>(`${environment.apiUrl}/posts/search`, { params });
}
```

Yeni bir interface gerekmiyor, mevcut `PagedResult<PostSummary>` kullanılır.

### Route

```ts
{
  path: 'search',
  loadComponent: () =>
    import('./pages/search/search.component').then(m => m.SearchComponent)
}
```

### Davranış detayları

- **Minimum uzunluk:** `q.length < 2` iken istek atılmaz (backend kuralıyla tutarlı); input'un altında "En az 2 karakter girin" uyarısı gösterilir.
- **Backend 400 (edge case):** trim sonrası 2 karakterin altına düşerse backend `BadRequest` döner; aynı uyarı mesajı bu durumda da gösterilir.
- **Sonuç yok:** "Sonuç bulunamadı" mesajı.
- **Hata:** HTTP hata durumunda "Arama sırasında bir hata oluştu" mesajı (generic — backend'de henüz global exception handling olmaması bilinen bir borç, burada scope dışı).
- **Loading:** İstek sırasında butonun `[disabled]` olması yeterli, ayrı bir spinner gerekmiyor (YAGNI).
- **Pagination:** `post-list.component`'teki Önceki/Sonraki + "Sayfa X / Y" deseni birebir kopyalanır.
- **Sonuç kartı:** `post-list`'teki `.post-card` ile aynı görünüm (başlık → `/posts/:slug` linki, yazar/tarih, tag'ler), like butonu **olmadan**.

### post-list entegrasyonu

`PostListComponent`'in template'inin üstüne küçük bir arama formu eklenir (input + submit). Submit edildiğinde `router.navigate(['/search'], { queryParams: { q } })` ile yönlendirir; `PostListComponent` kendi arama state'ini tutmaz, sadece giriş noktasıdır.

## Test / Doğrulama

Bu repoda otomatik frontend testi altyapısı yok (bkz. CLAUDE.md → Test Stratejisi). Doğrulama `npm start` ile manuel olarak yapılacak: arama kutusuna yazıp submit etme, sayfalama, boş sonuç, 2 karakterden az girilmesi, post-list'ten search'e geçiş.
