# Post Search UI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a `/search` page to `devblog-ui` that queries the existing backend `GET /posts/search?q&page&pageSize` endpoint, plus a search entry point on the post list page.

**Architecture:** New standalone `SearchComponent` under `devblog-ui/src/app/pages/search/`, registered as a lazy route (`/search`). It follows the exact pattern already used by `PostListComponent` (query-param-driven state, `Router.navigate` with `queryParamsHandling: 'merge'`) and the exact Taiga UI form pattern already used by `LoginComponent` (`tui-textfield` + `FormsModule` + `ngSubmit`). `PostService` gets one new method, `searchPosts`. `PostListComponent` gets a small search form that redirects to `/search`.

**Tech Stack:** Angular 22 standalone components, Taiga UI (`@taiga-ui/core`), RxJS via `HttpClient`, no state management library.

## Global Constraints

- Backend endpoint already exists and is not modified: `GET /posts/search?q=<queryString>&page=<page>&pageSize=<pageSize>` → `PagedResult<PostSummary>` on success, `400 Bad Request` with `{ message: "Arama sorgusu en az 2 karakter olmalıdır." }` if `q` is too short (`src/DevBlog.Api/Endpoints/PostsEndpoint.cs`).
- Frontend naming convention: files kebab-case (`search.component.ts`), class `SearchComponent`, folder `pages/search/` (CLAUDE.md → Naming Convention → Frontend).
- No `[innerHTML]` / `DomSanitizer` — use interpolation only (CLAUDE.md → Güvenlik Gereksinimleri → Frontend). Search results render plain text (title, author, tags) via `{{ }}` only.
- No automated frontend test infra exists in this repo (`angular.json` has no `test` architect, no `*.spec.ts` files) — do not add spec files or assume `ng test` works. Verification is manual via `npm start` (CLAUDE.md → Test Stratejisi).
- Like button is intentionally **not** included on search result cards (spec: out of scope).
- No debounce/typeahead — search fires only on submit (Enter or button click).

---

### Task 1: Add `searchPosts` to `PostService`

**Files:**
- Modify: `devblog-ui/src/app/services/post.service.ts`

**Interfaces:**
- Consumes: existing `PagedResult<T>` and `PostSummary` interfaces already defined in this file (no changes to them).
- Produces: `PostService.searchPosts(q: string, page = 1, pageSize = 10): Observable<PagedResult<PostSummary>>` — consumed by Task 2 (`SearchComponent`).

- [ ] **Step 1: Add the method**

Add this method to the `PostService` class in `devblog-ui/src/app/services/post.service.ts`, right after `getPost`:

```ts
  searchPosts(q: string, page = 1, pageSize = 10) {
    const params = new HttpParams().set('q', q).set('page', page).set('pageSize', pageSize);
    return this.http.get<PagedResult<PostSummary>>(`${environment.apiUrl}/posts/search`, { params });
  }
```

- [ ] **Step 2: Verify it compiles**

Run: `cd devblog-ui && npx tsc --noEmit -p tsconfig.app.json`
Expected: no new errors related to `post.service.ts`.

- [ ] **Step 3: Commit**

```bash
git add devblog-ui/src/app/services/post.service.ts
git commit -m "feat: PostService'e searchPosts metodu ekle"
```

---

### Task 2: Create `SearchComponent` and register `/search` route

**Files:**
- Create: `devblog-ui/src/app/pages/search/search.component.ts`
- Create: `devblog-ui/src/app/pages/search/search.component.html`
- Modify: `devblog-ui/src/app/app.routes.ts`

**Interfaces:**
- Consumes: `PostService.searchPosts(q, page, pageSize)` from Task 1; `PostSummary`/`PagedResult<PostSummary>` from `post.service.ts`.
- Produces: route `/search` accepting query params `q` (string), `page` (number, default `1`). Consumed by Task 3 (`PostListComponent` link target).

- [ ] **Step 1: Create `search.component.ts`**

```ts
import { ChangeDetectorRef, Component, inject, OnInit } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TuiTextfield, TuiLabel, TuiButton } from '@taiga-ui/core';
import { PostService, PostSummary } from '../../services/post.service';

@Component({
  selector: 'app-search',
  standalone: true,
  imports: [RouterLink, CommonModule, FormsModule, TuiTextfield, TuiLabel, TuiButton],
  templateUrl: './search.component.html',
  styles: `
    .search-page {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .search-form {
      display: flex;
      gap: 0.75rem;
      align-items: flex-end;
      max-width: 480px;
    }
    .search-hint {
      color: var(--tui-text-secondary);
      font-size: 0.875rem;
    }
    .post-list {
      display: flex;
      flex-direction: column;
      gap: 1rem;
      margin-bottom: 1.5rem;
    }
    .post-card {
      border: 1px solid var(--tui-border-normal);
      border-radius: var(--tui-radius-l);
      padding: 1rem 1.25rem;
    }
    .post-meta {
      color: var(--tui-text-secondary);
    }
    .post-tags {
      color: var(--tui-text-secondary);
    }
    .pagination {
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
  `
})
export class SearchComponent implements OnInit {
  private postService = inject(PostService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private cdr = inject(ChangeDetectorRef);

  queryInput = '';
  q = '';
  page = 1;
  pageSize = 10;
  results: PostSummary[] = [];
  totalPages = 0;
  hasSearched = false;
  loading = false;
  errorMessage = '';

  ngOnInit() {
    this.route.queryParamMap.subscribe((params) => {
      this.q = params.get('q') ?? '';
      this.queryInput = this.q;
      const parsedPage = parseInt(params.get('page') ?? '1', 10);
      this.page = Number.isNaN(parsedPage) || parsedPage < 1 ? 1 : parsedPage;

      if (this.q.trim().length < 2) {
        this.results = [];
        this.totalPages = 0;
        this.hasSearched = false;
        this.errorMessage = this.q.length > 0 ? 'En az 2 karakter girin.' : '';
        return;
      }

      this.runSearch();
    });
  }

  onSubmit() {
    this.router.navigate(['/search'], { queryParams: { q: this.queryInput, page: 1 } });
  }

  previousPage() {
    if (this.page > 1) {
      this.goToPage(this.page - 1);
    }
  }

  nextPage() {
    if (this.page < this.totalPages) {
      this.goToPage(this.page + 1);
    }
  }

  private goToPage(page: number) {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { page },
      queryParamsHandling: 'merge'
    });
  }

  private runSearch() {
    this.loading = true;
    this.errorMessage = '';
    this.postService.searchPosts(this.q, this.page, this.pageSize).subscribe({
      next: (result) => {
        this.results = result.items;
        this.totalPages = result.totalPages;
        this.hasSearched = true;
        this.loading = false;
        this.cdr.detectChanges();
      },
      error: (err) => {
        this.results = [];
        this.totalPages = 0;
        this.hasSearched = true;
        this.loading = false;
        this.errorMessage = err?.status === 400
          ? 'En az 2 karakter girin.'
          : 'Arama sırasında bir hata oluştu.';
        this.cdr.detectChanges();
      }
    });
  }
}
```

- [ ] **Step 2: Create `search.component.html`**

```html
<div class="search-page">
  <h1>Arama</h1>

  <form class="search-form" (ngSubmit)="onSubmit()">
    <tui-textfield>
      <label tuiLabel>Ara</label>
      <input tuiTextfield [(ngModel)]="queryInput" name="q" placeholder="Başlık, içerik veya etiket...">
    </tui-textfield>
    <button appearance="primary" tuiButton type="submit">Ara</button>
  </form>

  @if (errorMessage) {
    <p class="search-hint">{{ errorMessage }}</p>
  }

  @if (hasSearched && !errorMessage) {
    @if (results.length === 0) {
      <p class="search-hint">Sonuç bulunamadı.</p>
    } @else {
      <div class="post-list">
        @for (post of results; track post.id) {
          <div class="post-card">
            <h5>
              <a [routerLink]="['/posts', post.slug]">{{ post.title }}</a>
            </h5>
            <small class="post-meta">{{ post.author }} | {{ post.publishedAt | date:'mediumDate' }}</small>
            <p class="post-tags"><em>{{ post.tags }}</em></p>
          </div>
        }
      </div>

      <div class="pagination">
        <button appearance="secondary" tuiButton (click)="previousPage()" [disabled]="page <= 1">Önceki</button>
        <span>Sayfa {{ page }} / {{ totalPages }}</span>
        <button appearance="secondary" tuiButton (click)="nextPage()" [disabled]="page >= totalPages">Sonraki</button>
      </div>
    }
  }
</div>
```

- [ ] **Step 3: Register the route**

In `devblog-ui/src/app/app.routes.ts`, add this entry to the `routes` array (after the `comments` entry, before `login`):

```ts
  {
    path: 'search',
    loadComponent: () =>
      import('./pages/search/search.component').then(m => m.SearchComponent)
  },
```

- [ ] **Step 4: Verify it compiles**

Run: `cd devblog-ui && npx tsc --noEmit -p tsconfig.app.json`
Expected: no errors related to `search.component.ts`, `search.component.html`, or `app.routes.ts`.

- [ ] **Step 5: Commit**

```bash
git add devblog-ui/src/app/pages/search devblog-ui/src/app/app.routes.ts
git commit -m "feat: /search route ve SearchComponent ekle"
```

---

### Task 3: Add search entry point to `PostListComponent`

**Files:**
- Modify: `devblog-ui/src/app/pages/post-list/post-list.component.ts`
- Modify: `devblog-ui/src/app/pages/post-list/post-list.component.html`

**Interfaces:**
- Consumes: `/search` route from Task 2 (navigates via `router.navigate(['/search'], { queryParams: { q } })`).
- Produces: nothing consumed by later tasks (final task in this plan).

- [ ] **Step 1: Add imports, inject `Router` is already present, add `searchInput` state and `onSearchSubmit` method**

In `devblog-ui/src/app/pages/post-list/post-list.component.ts`:

Change the imports line:
```ts
import { CommonModule } from '@angular/common';
```
to:
```ts
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
```

Change:
```ts
import { TuiButton, TuiIcon } from '@taiga-ui/core';
```
to:
```ts
import { TuiButton, TuiIcon, TuiTextfield, TuiLabel } from '@taiga-ui/core';
```

Change the `imports` array in `@Component`:
```ts
  imports: [RouterLink, CommonModule, TuiButton, TuiIcon],
```
to:
```ts
  imports: [RouterLink, CommonModule, FormsModule, TuiButton, TuiIcon, TuiTextfield, TuiLabel],
```

Add this field near the other fields (`posts`, `page`, etc.):
```ts
  searchInput = '';
```

Add this method to the class body (e.g. right after `ngOnInit`):
```ts
  onSearchSubmit() {
    if (this.searchInput.trim().length === 0) {
      return;
    }
    this.router.navigate(['/search'], { queryParams: { q: this.searchInput } });
  }
```

- [ ] **Step 2: Add the search form to the template**

In `devblog-ui/src/app/pages/post-list/post-list.component.html`, insert this block right after `<h1>Posts</h1>` and before `<div class="post-list">`:

```html
<form class="search-entry" (ngSubmit)="onSearchSubmit()">
  <tui-textfield>
    <label tuiLabel>Ara</label>
    <input tuiTextfield [(ngModel)]="searchInput" name="searchInput" placeholder="Yazılarda ara...">
  </tui-textfield>
  <button appearance="primary" tuiButton type="submit">Ara</button>
</form>
```

- [ ] **Step 3: Add styling for the new form**

In `devblog-ui/src/app/pages/post-list/post-list.component.ts`, add this rule inside the `styles` template literal (after `.post-list { ... }`):

```css
    .search-entry {
      display: flex;
      gap: 0.75rem;
      align-items: flex-end;
      max-width: 480px;
      margin-bottom: 1rem;
    }
```

- [ ] **Step 4: Verify it compiles**

Run: `cd devblog-ui && npx tsc --noEmit -p tsconfig.app.json`
Expected: no errors related to `post-list.component.ts` or its template.

- [ ] **Step 5: Manual verification**

Run: `cd devblog-ui && npm start`
Then in a browser:
1. Go to `http://localhost:4200/posts` — confirm the search box appears above the post list.
2. Type a 1-character query and submit — confirm redirect to `/search?q=<char>` and the "En az 2 karakter girin." hint is shown, no request errors in the network tab.
3. Type a query matching an existing seeded post (e.g. a word from a post title) and submit — confirm results render as cards linking to `/posts/:slug`, with author/date/tags, no like button.
4. If results span more than one page, confirm Önceki/Sonraki update the `page` query param and results.
5. Search for something with no matches — confirm "Sonuç bulunamadı." is shown.
6. Click a result's title — confirm it navigates to the correct post detail page.

Expected: all six checks pass with no console errors.

- [ ] **Step 6: Commit**

```bash
git add devblog-ui/src/app/pages/post-list/post-list.component.ts devblog-ui/src/app/pages/post-list/post-list.component.html
git commit -m "feat: post-list sayfasına arama giriş noktası ekle"
```
