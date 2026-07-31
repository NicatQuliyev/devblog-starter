# Post CommentCount Design

## Amaç

Post listeleme (`GET /posts`, `GET /posts/search`) ve detay (`GET /posts/{slug}`) response'larına, o postun kaç yorum içerdiğini gösteren bir `CommentCount` alanı eklemek. Frontend'de post kartlarında bu sayı bir etiket olarak gösterilecek.

## Yaklaşım

`LikeCount` ile aynı desen izlenir: **hesaplanan (computed) alan**, kalıcı DB kolonu değil. Migration gerekmez, veri her zaman güncel olur, tutarsızlık riski taşımaz.

## Backend Değişiklikleri

- `ICommentRepository`'ye `Task<Dictionary<int,int>> GetCommentCountsAsync(IEnumerable<int> postIds)` eklenir; `CommentRepository`'de `PostLikeRepository.GetLikeCountsAsync` ile birebir aynı desende (`GroupBy` + `Count`) implemente edilir.
- `PostSummaryResponse` record'una (`PostsEndpoint.cs`) `int CommentCount` alanı eklenir.
- `PostService` (`GetPostsAsync`, `SearchPostsAsync`), `ICommentRepository`'yi de inject eder; `likeCounts` alınırken aynı şekilde `commentCounts` de alınıp `PostSummaryResponse`'a geçirilir.
- `GET /posts/{slug}` (`PostsEndpoint.cs`) zaten `Comments`'i `Include` ediyor; ek sorguya gerek yok, response'a `CommentCount = post.Comments.Count()` eklenir.

## Frontend Değişiklikleri

- `PostSummary` interface'ine (`post.service.ts`) `commentCount: number` eklenir.
- `post-list.component.html`'deki kart içinde, beğen butonunun yanına yorum sayısını gösteren bir etiket eklenir (`tui-icon` ile, örn. yorum ikonu + `{{ post.commentCount }}`).

## Kapsam Dışı

- Yorum moderasyonu, silinen yorumların sayıma etkisi (zaten hesaplanan alan olduğu için otomatik doğru).
- Test altyapısı kurulumu (repo'da otomatik test yok, bkz. CLAUDE.md Test Stratejisi).

## Onay

Kullanıcı tarafından onaylandı (2026-07-31).
