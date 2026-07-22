# Plan: `GET /comments` için Frontend Sayfa/Bileşen Yapısı

> **Durum:** Uygulandı. Aşağıdaki plan, `devblog-ui` içinde `/comments` sayfası eklenirken izlenen tasarımdır.

## Context

Backend'de `CommentsEndpoint.cs` içinde `GET /comments?page=&pageSize=` adında, tüm postlardaki yorumları (hangi posta ait olduğu `postSlug`/`postTitle` ile birlikte) sayfalı şekilde dönen, DTO tabanlı (`CommentResponse`/`GetCommentsResponse`) bir endpoint zaten mevcut — fakat bu endpoint frontend'den hiç tüketilmiyordu. Frontend'de yorumlar yalnızca `post-detail` sayfasında, `GET /posts/{slug}` response'una gömülü `post.comments` dizisi üzerinden (sayfalama olmadan) gösteriliyordu.

Amaç: bu global, sayfalı `GET /comments` endpoint'ini kullanan, tüm yorumları post bilgisiyle birlikte listeleyen, herkese açık yeni bir sayfa eklemek — mevcut `post-list` sayfasının deseniyle (query-param tabanlı sayfalama, servis katmanı, standalone lazy route) birebir uyumlu.

Kullanıcıyla netleştirildi: (1) hedef `GET /comments` (embedded post.comments değil), (2) sayfa herkese açık olacak ve nav'a link eklenecek.

## Mevcut Desenler (referans)

- **Servis katmanı:** `devblog-ui/src/app/services/post.service.ts` — `PostSummary`, `PagedResult<T>`, `PostDetail`, `Comment` interface'leri burada tanımlı; `getPosts(page, pageSize)` metodu `HttpParams` ile `${environment.apiUrl}/posts` çağırıyor.
- **Sayfa (liste + sayfalama) deseni:** `devblog-ui/src/app/pages/post-list/post-list.component.ts` + `.html` — `ActivatedRoute.queryParamMap` üzerinden `page` okunuyor, `loadPosts()` servis çağrısı yapıp `ChangeDetectorRef.detectChanges()` ile manuel CD tetikliyor, `previousPage()`/`nextPage()`/`goToPage()` ile `router.navigate` + `queryParamsHandling: 'merge'` kullanılıyor. Template'te `@for` ile liste, altta `Önceki`/`Sonraki` butonlu `.pagination` div'i var.
- **Route:** `devblog-ui/src/app/app.routes.ts` — tüm route'lar `loadComponent` ile standalone lazy import.
- **Nav:** `devblog-ui/src/app/app.component.ts` — inline template içinde `<nav>` altında `routerLink` ile birkaç link.

## Yapılacak Değişiklikler

### 1. Yeni servis: `devblog-ui/src/app/services/comment.service.ts`

Backend'in `/comments` endpoint'i `/posts*` kapsamının dışında olduğundan (mevcut `PostService` açıklaması "`/posts*` için tipli HTTP çağrıları" ile sınırlı), ayrı bir `CommentService` eklenir — bu, backend'deki `CommentsEndpoint`/`CommentService` ayrımıyla da tutarlı.

```typescript
import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { environment } from '../../environments/environment';
import { PagedResult } from './post.service';

export interface CommentSummary {
  id: number;
  authorName: string;
  body: string;
  createdAt: string;
  postId: number;
  postSlug: string;
  postTitle: string;
}

@Injectable({ providedIn: 'root' })
export class CommentService {
  private http = inject(HttpClient);

  getComments(page = 1, pageSize = 10) {
    const params = new HttpParams().set('page', page).set('pageSize', pageSize);
    return this.http.get<PagedResult<CommentSummary>>(`${environment.apiUrl}/comments`, { params });
  }
}
```

- `CommentSummary` ismi mevcut `PostSummary` konvansiyonuyla (`<Özellik>Summary`) uyumlu; var olan `Comment` interface'i (embedded, `postSlug`/`postTitle` içermeyen) ile karıştırılmaması için farklı isim kullanılıyor.
- `PagedResult<T>` yeniden tanımlanmaz, `post.service.ts`'ten import edilip tekrar kullanılır (zaten `export` edilmiş durumda).

### 2. Yeni sayfa: `devblog-ui/src/app/pages/comment-list/comment-list.component.ts` + `.html`

`post-list.component.ts` ile bire bir aynı iskelet, `CommentService.getComments` kullanacak şekilde:

```typescript
import { ChangeDetectorRef, Component, inject, OnInit } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CommonModule } from '@angular/common';
import { CommentService, CommentSummary } from '../../services/comment.service';

@Component({
  selector: 'app-comment-list',
  standalone: true,
  imports: [RouterLink, CommonModule],
  templateUrl: './comment-list.component.html'
})
export class CommentListComponent implements OnInit {
  private commentService = inject(CommentService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private cdr = inject(ChangeDetectorRef);
  comments: CommentSummary[] = [];
  page = 1;
  pageSize = 10;
  totalPages = 0;

  ngOnInit() {
    this.route.queryParamMap.subscribe((params) => {
      const parsedPage = parseInt(params.get('page') ?? '1', 10);
      this.page = Number.isNaN(parsedPage) || parsedPage < 1 ? 1 : parsedPage;
      this.loadComments();
    });
  }

  loadComments() {
    this.commentService.getComments(this.page, this.pageSize).subscribe((result) => {
      this.comments = result.items;
      this.totalPages = result.totalPages;
      this.cdr.detectChanges();
    });
  }

  previousPage() {
    if (this.page > 1) this.goToPage(this.page - 1);
  }

  nextPage() {
    if (this.page < this.totalPages) this.goToPage(this.page + 1);
  }

  private goToPage(page: number) {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { page },
      queryParamsHandling: 'merge'
    });
  }
}
```

Template (`comment-list.component.html`), `post-list.component.html` ile aynı düzen; her yorumun ait olduğu posta link verilir (`postSlug` üzerinden):

```html
<h1>Yorumlar</h1>
<ul>
  @for (comment of comments; track comment.id) {
    <li>
      <p>{{ comment.body }}</p>
      <small>
        <strong>{{ comment.authorName }}</strong> —
        {{ comment.createdAt | date:'short' }} —
        <a [routerLink]="['/posts', comment.postSlug]">{{ comment.postTitle }}</a>
      </small>
    </li>
  }
</ul>

<div class="pagination">
  <button (click)="previousPage()" [disabled]="page <= 1">Önceki</button>
  <span>Sayfa {{ page }} / {{ totalPages }}</span>
  <button (click)="nextPage()" [disabled]="page >= totalPages">Sonraki</button>
</div>
```

### 3. Route ekleme: `devblog-ui/src/app/app.routes.ts`

`posts/:slug` ile `login` arasına eklendi:

```typescript
{
  path: 'comments',
  loadComponent: () =>
    import('./pages/comment-list/comment-list.component').then(m => m.CommentListComponent)
}
```

### 4. Nav linki: `devblog-ui/src/app/app.component.ts`

```html
<nav>
  <a routerLink="/posts">Posts</a> |
  <a routerLink="/comments">Comments</a> |
  <a routerLink="/login">Login</a>
</nav>
```

## Kapsam Dışı

- `GET /posts/{slug}` içine gömülü `post.comments` gösterimi (post-detail sayfası) değiştirilmedi.
- Backend'de herhangi bir değişiklik yapılmadı (endpoint zaten mevcuttu).
- Yorum moderasyonu, silme/gizleme, filtreleme (post'a göre) kapsam dışı bırakıldı.

## Doğrulama

1. Backend'i çalıştır: `dotnet run --project src/DevBlog.Api/DevBlog.Api.csproj`.
2. Frontend'i çalıştır: `cd devblog-ui && npm start`.
3. Tarayıcıda `http://localhost:4200/comments` adresine git; en az bir sayfa yorum listelendiğini, her satırda yazar/tarih/ait olduğu post linkinin göründüğünü doğrula (seed verisiyle en az birkaç yorum olmalı).
4. Sayfalama butonlarıyla (`Önceki`/`Sonraki`) ileri/geri gidip URL'nin `?page=` query param'ını güncellediğini ve listenin buna göre değiştiğini doğrula.
5. Nav'daki "Comments" linkine tıklayıp sayfaya doğru yönlendiğini doğrula.
6. Post linkine tıklayıp ilgili post-detail sayfasına gittiğini doğrula.

`npx ng build --configuration development` ile derleme doğrulandı; `comment-list-component` ayrı bir lazy chunk olarak başarıyla üretildi. (Production konfigürasyonlu `ng build`, bu değişiklikten bağımsız, önceden var olan bir `environment.production.ts` eksikliği nedeniyle başarısız oluyor — bkz. `angular.json`.)
