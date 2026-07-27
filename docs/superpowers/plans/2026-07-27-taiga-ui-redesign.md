# Taiga UI Redesign Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace Bootstrap with Taiga UI (dark theme) across the `devblog-ui` Angular frontend — install/configure the library, then swap every Bootstrap class in the nav shell and the 4 pages for the equivalent Taiga UI component.

**Architecture:** Pure template/config swap. No component `.ts` business logic changes (services, `ngModel` bindings, click handlers stay identical) — only `@Component.imports` arrays gain the Taiga UI directives/components each template now uses, and `.html` files are rewritten against Taiga UI's component API.

**Tech Stack:** Angular 22 (standalone components), Taiga UI 5.17.0 (`@taiga-ui/core`, `@taiga-ui/kit`, `@taiga-ui/cdk`, `@taiga-ui/icons`, `@taiga-ui/styles`), no automated frontend test runner in this repo.

## Global Constraints

- Taiga UI version: 5.17.0 (confirmed peer-compatible with Angular ≥19; project is on Angular 22).
- Dark theme only — no light/dark toggle.
- No new pages, routes, or features. No search UI, no admin "create post" UI.
- No changes to `PostService`, `AuthService`, `authInterceptor`, or `app.routes.ts`.
- No changes to backend.
- No automated tests exist for this frontend (per CLAUDE.md) — verification is `npm run build` (compile-time check) plus manual `npm start` walkthrough.
- Every step below uses PowerShell syntax per this environment; run from `devblog-ui/` unless noted.

---

### Task 1: Install and configure Taiga UI, remove Bootstrap

**Files:**
- Modify: `devblog-ui/package.json` (via npm install/uninstall)
- Modify: `devblog-ui/angular.json:26-30` (styles + assets arrays)
- Modify: `devblog-ui/src/styles.css`
- Modify: `devblog-ui/src/app/app.config.ts`

**Interfaces:**
- Produces: Taiga UI packages available for import in all later tasks (`@taiga-ui/core`, `@taiga-ui/kit`, `@taiga-ui/cdk`, `@taiga-ui/icons`); Taiga UI theme/font CSS and icon assets wired into the build; `provideAnimations()` registered so Taiga UI's animated components (buttons, notifications) work at runtime.

- [ ] **Step 1: Install Taiga UI packages**

Run from `devblog-ui/`:
```
npm install @taiga-ui/core@5.17.0 @taiga-ui/kit@5.17.0 @taiga-ui/cdk@5.17.0 @taiga-ui/icons @taiga-ui/styles@5.17.0
```

- [ ] **Step 2: Remove Bootstrap**

Run from `devblog-ui/`:
```
npm uninstall bootstrap
```

- [ ] **Step 3: Remove the Bootstrap import from `src/styles.css`**

Current content of `devblog-ui/src/styles.css`:
```css
@import "bootstrap/dist/css/bootstrap.min.css";
```

Replace the entire file content with an empty stylesheet (component-specific styling in later tasks relies on Taiga's CSS custom properties, not this file):
```css
```

- [ ] **Step 4: Wire Taiga UI stylesheets and icon assets into `angular.json`**

In `devblog-ui/angular.json`, under `projects.devblog-ui.architect.build.options`, change:
```json
"assets": [
  { "glob": "**/*", "input": "src/assets", "output": "assets" },
  { "glob": "favicon.ico", "input": "src", "output": "" }
],
"styles": ["src/styles.css"],
```
to:
```json
"assets": [
  { "glob": "**/*", "input": "src/assets", "output": "assets" },
  { "glob": "favicon.ico", "input": "src", "output": "" },
  { "glob": "**/*", "input": "node_modules/@taiga-ui/icons/src", "output": "assets/taiga-ui/icons" }
],
"styles": [
  "@taiga-ui/styles/taiga-ui-theme.less",
  "@taiga-ui/styles/taiga-ui-fonts.less",
  "src/styles.css"
],
```

- [ ] **Step 5: Add `provideAnimations()` to `app.config.ts`**

Current content of `devblog-ui/src/app/app.config.ts`:
```typescript
import { ApplicationConfig, provideZoneChangeDetection } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { routes } from './app.routes';
import { authInterceptor } from './services/auth.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes),
    provideHttpClient(withInterceptors([authInterceptor]))
  ]
};
```

Replace with:
```typescript
import { ApplicationConfig, provideZoneChangeDetection } from '@angular/core';
import { provideAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { routes } from './app.routes';
import { authInterceptor } from './services/auth.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideAnimations(),
    provideRouter(routes),
    provideHttpClient(withInterceptors([authInterceptor]))
  ]
};
```

- [ ] **Step 6: Verify the build compiles**

Run from `devblog-ui/`:
```
npm run build
```
Expected: build succeeds with no errors (warnings about unused Taiga UI styles are fine — Taiga UI is not yet used in any template at this point).

- [ ] **Step 7: Commit**

```bash
git add devblog-ui/package.json devblog-ui/package-lock.json devblog-ui/angular.json devblog-ui/src/styles.css devblog-ui/src/app/app.config.ts
git commit -m "chore: Taiga UI kur, Bootstrap'ı kaldır"
```

---

### Task 2: Rewrite the app shell (`app.component.ts`) with `tui-root` and a Taiga UI nav bar

**Files:**
- Modify: `devblog-ui/src/app/app.component.ts` (entire file — template is inline)

**Interfaces:**
- Consumes: `TuiRoot`, `TuiLink`, `TuiIcon` from `@taiga-ui/core` (installed in Task 1).
- Produces: dark-themed `<tui-root>` wrapper that every routed page in Tasks 3-6 renders inside.

- [ ] **Step 1: Replace `app.component.ts` content**

Current content of `devblog-ui/src/app/app.component.ts`:
```typescript
import { Component } from '@angular/core';
import { RouterOutlet, RouterLink } from '@angular/router';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink],
  template: `
    <nav class="navbar navbar-expand navbar-dark bg-dark mb-4">
      <div class="container">
        <a class="navbar-brand" routerLink="/posts">DevBlog</a>
        <div class="navbar-nav">
          <a class="nav-link" routerLink="/posts">Posts</a>
          <a class="nav-link" routerLink="/comments">Comments</a>
          <a class="nav-link" routerLink="/login">Login</a>
        </div>
      </div>
    </nav>
    <main class="container pb-5">
      <router-outlet />
    </main>
  `
})
export class AppComponent {}
```

Replace with:
```typescript
import { Component } from '@angular/core';
import { RouterOutlet, RouterLink } from '@angular/router';
import { TuiRoot, TuiLink, TuiIcon } from '@taiga-ui/core';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, TuiRoot, TuiLink, TuiIcon],
  template: `
    <tui-root tuiTheme="dark">
      <header class="app-header">
        <a class="app-brand" routerLink="/posts">DevBlog</a>
        <nav class="app-nav">
          <a tuiLink routerLink="/posts">
            <tui-icon icon="@tui.list" />
            Posts
          </a>
          <a tuiLink routerLink="/comments">
            <tui-icon icon="@tui.message-circle" />
            Comments
          </a>
          <a tuiLink routerLink="/login">
            <tui-icon icon="@tui.log-in" />
            Login
          </a>
        </nav>
      </header>
      <main class="app-main">
        <router-outlet />
      </main>
    </tui-root>
  `,
  styles: `
    .app-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 1rem 1.5rem;
      background: var(--tui-background-neutral-1);
      border-bottom: 1px solid var(--tui-border-normal);
    }
    .app-brand {
      font-weight: 700;
      font-size: 1.25rem;
      color: var(--tui-text-primary);
      text-decoration: none;
    }
    .app-nav {
      display: flex;
      gap: 1.5rem;
    }
    .app-nav a {
      display: inline-flex;
      align-items: center;
      gap: 0.375rem;
    }
    .app-main {
      max-width: 960px;
      margin: 0 auto;
      padding: 1.5rem 1.5rem 3rem;
    }
  `
})
export class AppComponent {}
```

- [ ] **Step 2: Verify the build compiles**

Run from `devblog-ui/`:
```
npm run build
```
Expected: build succeeds with no errors.

- [ ] **Step 3: Commit**

```bash
git add devblog-ui/src/app/app.component.ts
git commit -m "feat: app shell'i Taiga UI tui-root ve nav ile yeniden tasarla"
```

---

### Task 3: Rewrite `login` page with Taiga UI

**Files:**
- Modify: `devblog-ui/src/app/pages/login/login.component.ts`
- Modify: `devblog-ui/src/app/pages/login/login.component.html`

**Interfaces:**
- Consumes: `TuiTextfield`, `TuiLabel`, `TuiButton`, `TuiNotification` from `@taiga-ui/core` (installed Task 1).
- No changes to `LoginComponent` class members (`username`, `password`, `error`, `login()`).

- [ ] **Step 1: Add Taiga UI imports to `login.component.ts`**

Current `imports` array in `devblog-ui/src/app/pages/login/login.component.ts`:
```typescript
imports: [FormsModule, CommonModule],
```

Replace with:
```typescript
imports: [FormsModule, CommonModule, TuiTextfield, TuiLabel, TuiButton, TuiNotification],
```

And add the import statement at the top of the file, after the existing `AuthService` import:
```typescript
import { TuiTextfield, TuiLabel, TuiButton, TuiNotification } from '@taiga-ui/core';
```

- [ ] **Step 2: Rewrite `login.component.html`**

Current content:
```html
<div class="col-md-6 col-lg-4 mx-auto">
  <h1 class="mb-4">Login</h1>
  @if (error) {
    <div class="alert alert-danger">{{ error }}</div>
  }
  <form (ngSubmit)="login()">
    <div class="mb-3">
      <label class="form-label">Username</label>
      <input class="form-control" [(ngModel)]="username" name="username" required>
    </div>
    <div class="mb-3">
      <label class="form-label">Password</label>
      <input class="form-control" type="password" [(ngModel)]="password" name="password" required>
    </div>
    <button class="btn btn-primary" type="submit">Login</button>
  </form>
</div>
```

Replace with:
```html
<div class="login-page">
  <h1>Login</h1>
  @if (error) {
    <div appearance="negative" tuiNotification>{{ error }}</div>
  }
  <form (ngSubmit)="login()">
    <tui-textfield>
      <label tuiLabel>Username</label>
      <input tuiTextfield [(ngModel)]="username" name="username" required>
    </tui-textfield>
    <tui-textfield>
      <label tuiLabel>Password</label>
      <input tuiTextfield type="password" [(ngModel)]="password" name="password" required>
    </tui-textfield>
    <button appearance="primary" tuiButton type="submit">Login</button>
  </form>
</div>
```

- [ ] **Step 3: Add layout styles for the login page**

`devblog-ui/src/app/pages/login/login.component.ts` currently has no `styles`/`styleUrl`. Add a `styles` property to the `@Component` decorator (after `templateUrl: './login.component.html'`):
```typescript
  templateUrl: './login.component.html',
  styles: `
    .login-page {
      max-width: 360px;
      margin: 0 auto;
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    form {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
  `
```

- [ ] **Step 4: Verify the build compiles**

Run from `devblog-ui/`:
```
npm run build
```
Expected: build succeeds with no errors.

- [ ] **Step 5: Commit**

```bash
git add devblog-ui/src/app/pages/login/login.component.ts devblog-ui/src/app/pages/login/login.component.html
git commit -m "feat: login sayfasını Taiga UI bileşenleriyle yeniden tasarla"
```

---

### Task 4: Rewrite `post-list` page with Taiga UI

**Files:**
- Modify: `devblog-ui/src/app/pages/post-list/post-list.component.ts`
- Modify: `devblog-ui/src/app/pages/post-list/post-list.component.html`

**Interfaces:**
- Consumes: `TuiButton`, `TuiIcon` from `@taiga-ui/core` (installed Task 1).
- No changes to `PostListComponent` class members (`posts`, `page`, `pageSize`, `totalPages`, `likingSlugs`, `likePost()`, `previousPage()`, `nextPage()`).

- [ ] **Step 1: Add Taiga UI imports to `post-list.component.ts`**

Current `imports` array in `devblog-ui/src/app/pages/post-list/post-list.component.ts`:
```typescript
imports: [RouterLink, CommonModule],
```

Replace with:
```typescript
imports: [RouterLink, CommonModule, TuiButton, TuiIcon],
```

And add the import statement at the top of the file, after the existing `PostService` import:
```typescript
import { TuiButton, TuiIcon } from '@taiga-ui/core';
```

- [ ] **Step 2: Rewrite `post-list.component.html`**

Current content:
```html
<h1 class="mb-4">Posts</h1>
<div class="list-group mb-4">
  @for (post of posts; track post.id) {
    <div class="list-group-item">
      <div class="d-flex w-100 justify-content-between align-items-start">
        <h5 class="mb-1">
          <a [routerLink]="['/posts', post.slug]">{{ post.title }}</a>
        </h5>
      </div>
      <small class="text-muted"> — {{ post.author }} | {{ post.publishedAt | date:'mediumDate' }}</small>
      <p class="mb-2"><em>{{ post.tags }}</em></p>
      <button class="btn btn-outline-primary btn-sm" (click)="likePost(post)" [disabled]="likingSlugs.has(post.slug)">
        👍 Beğen ({{ post.likeCount }})
      </button>
    </div>
  }
</div>

<div class="d-flex justify-content-between align-items-center">
  <button class="btn btn-secondary" (click)="previousPage()" [disabled]="page <= 1">Önceki</button>
  <span>Sayfa {{ page }} / {{ totalPages }}</span>
  <button class="btn btn-secondary" (click)="nextPage()" [disabled]="page >= totalPages">Sonraki</button>
</div>
```

Replace with:
```html
<h1>Posts</h1>
<div class="post-list">
  @for (post of posts; track post.id) {
    <div class="post-card">
      <h5>
        <a [routerLink]="['/posts', post.slug]">{{ post.title }}</a>
      </h5>
      <small class="post-meta">{{ post.author }} | {{ post.publishedAt | date:'mediumDate' }}</small>
      <p class="post-tags"><em>{{ post.tags }}</em></p>
      <button appearance="outline" size="s" tuiButton (click)="likePost(post)" [disabled]="likingSlugs.has(post.slug)">
        <tui-icon icon="@tui.thumbs-up" />
        Beğen ({{ post.likeCount }})
      </button>
    </div>
  }
</div>

<div class="pagination">
  <button appearance="secondary" tuiButton (click)="previousPage()" [disabled]="page <= 1">Önceki</button>
  <span>Sayfa {{ page }} / {{ totalPages }}</span>
  <button appearance="secondary" tuiButton (click)="nextPage()" [disabled]="page >= totalPages">Sonraki</button>
</div>
```

- [ ] **Step 3: Add layout styles for the post list**

Add a `styles` property to the `@Component` decorator in `post-list.component.ts` (after `templateUrl: './post-list.component.html'`):
```typescript
  templateUrl: './post-list.component.html',
  styles: `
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
```

- [ ] **Step 4: Verify the build compiles**

Run from `devblog-ui/`:
```
npm run build
```
Expected: build succeeds with no errors.

- [ ] **Step 5: Commit**

```bash
git add devblog-ui/src/app/pages/post-list/post-list.component.ts devblog-ui/src/app/pages/post-list/post-list.component.html
git commit -m "feat: post listesini Taiga UI bileşenleriyle yeniden tasarla"
```

---

### Task 5: Rewrite `post-detail` page with Taiga UI

**Files:**
- Modify: `devblog-ui/src/app/pages/post-detail/post-detail.component.ts`
- Modify: `devblog-ui/src/app/pages/post-detail/post-detail.component.html`

**Interfaces:**
- Consumes: `TuiButton`, `TuiIcon`, `TuiTextfield`, `TuiLabel`, `TuiTextarea`, `TuiNotification` (`TuiTextarea` from `@taiga-ui/kit`, the rest from `@taiga-ui/core` — installed Task 1).
- No changes to `PostDetailComponent` class members (`post`, `commentAuthor`, `commentBody`, `submitted`, `isLiking`, `likePost()`, `submitComment()`).

- [ ] **Step 1: Add Taiga UI imports to `post-detail.component.ts`**

Current `imports` array in `devblog-ui/src/app/pages/post-detail/post-detail.component.ts`:
```typescript
imports: [CommonModule, FormsModule],
```

Replace with:
```typescript
imports: [CommonModule, FormsModule, TuiButton, TuiIcon, TuiTextfield, TuiLabel, TuiTextarea, TuiNotification],
```

And add the import statements at the top of the file, after the existing `PostService` import:
```typescript
import { TuiButton, TuiIcon, TuiTextfield, TuiLabel, TuiNotification } from '@taiga-ui/core';
import { TuiTextarea } from '@taiga-ui/kit';
```

- [ ] **Step 2: Rewrite `post-detail.component.html`**

Current content:
```html
@if (post) {
  <article class="mb-5">
    <h1>{{ post.title }}</h1>
    <p class="text-muted">{{ post.author }} | {{ post.publishedAt | date:'mediumDate' }} | {{ post.tags }}</p>
    <div class="mb-3">{{ post.content }}</div>

    <button class="btn btn-outline-primary" (click)="likePost()" [disabled]="isLiking || post.hasLiked">
      @if (post.hasLiked) {
        👍 Beğenildi ({{ post.likeCount }})
      } @else {
        👍 Beğen ({{ post.likeCount }})
      }
    </button>
  </article>

  <section>
    <h2>Comments</h2>
    <div class="list-group mb-4">
      @for (c of post.comments; track c.id) {
        <div class="list-group-item">
          <strong>{{ c.authorName }}</strong> <small class="text-muted">{{ c.createdAt | date:'short' }}</small>
          <p class="mb-0">{{ c.body }}</p>
        </div>
      }
    </div>

    <h3>Add a comment</h3>
    @if (submitted) {
      <div class="alert alert-success">Comment submitted!</div>
    }
    <form (ngSubmit)="submitComment()">
      <div class="mb-3">
        <input class="form-control" [(ngModel)]="commentAuthor" name="author" placeholder="Your name" required>
      </div>
      <div class="mb-3">
        <textarea class="form-control" [(ngModel)]="commentBody" name="body" placeholder="Your comment" required></textarea>
      </div>
      <button class="btn btn-primary" type="submit">Submit</button>
    </form>
  </section>
} @else {
  <p>Loading...</p>
}
```

Replace with:
```html
@if (post) {
  <article class="post-article">
    <h1>{{ post.title }}</h1>
    <p class="post-meta">{{ post.author }} | {{ post.publishedAt | date:'mediumDate' }} | {{ post.tags }}</p>
    <div class="post-content">{{ post.content }}</div>

    <button appearance="outline" tuiButton (click)="likePost()" [disabled]="isLiking || post.hasLiked">
      <tui-icon icon="@tui.thumbs-up" />
      @if (post.hasLiked) {
        Beğenildi ({{ post.likeCount }})
      } @else {
        Beğen ({{ post.likeCount }})
      }
    </button>
  </article>

  <section>
    <h2>Comments</h2>
    <div class="comment-list">
      @for (c of post.comments; track c.id) {
        <div class="comment-card">
          <strong>{{ c.authorName }}</strong> <small class="post-meta">{{ c.createdAt | date:'short' }}</small>
          <p>{{ c.body }}</p>
        </div>
      }
    </div>

    <h3>Add a comment</h3>
    @if (submitted) {
      <div appearance="positive" tuiNotification>Comment submitted!</div>
    }
    <form (ngSubmit)="submitComment()">
      <tui-textfield>
        <label tuiLabel>Your name</label>
        <input tuiTextfield [(ngModel)]="commentAuthor" name="author" required>
      </tui-textfield>
      <tui-textfield>
        <label tuiLabel>Your comment</label>
        <textarea tuiTextarea [(ngModel)]="commentBody" name="body" required></textarea>
      </tui-textfield>
      <button appearance="primary" tuiButton type="submit">Submit</button>
    </form>
  </section>
} @else {
  <p>Loading...</p>
}
```

- [ ] **Step 3: Add layout styles for the post detail page**

Add a `styles` property to the `@Component` decorator in `post-detail.component.ts` (after `templateUrl: './post-detail.component.html'`):
```typescript
  templateUrl: './post-detail.component.html',
  styles: `
    .post-article {
      margin-bottom: 2.5rem;
    }
    .post-meta {
      color: var(--tui-text-secondary);
    }
    .post-content {
      margin: 1rem 0;
    }
    .comment-list {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      margin-bottom: 1.5rem;
    }
    .comment-card {
      border: 1px solid var(--tui-border-normal);
      border-radius: var(--tui-radius-l);
      padding: 0.75rem 1rem;
    }
    form {
      display: flex;
      flex-direction: column;
      gap: 1rem;
      max-width: 480px;
    }
  `
```

- [ ] **Step 4: Verify the build compiles**

Run from `devblog-ui/`:
```
npm run build
```
Expected: build succeeds with no errors.

- [ ] **Step 5: Commit**

```bash
git add devblog-ui/src/app/pages/post-detail/post-detail.component.ts devblog-ui/src/app/pages/post-detail/post-detail.component.html
git commit -m "feat: post detay sayfasını Taiga UI bileşenleriyle yeniden tasarla"
```

---

### Task 6: Rewrite `comment-list` page with Taiga UI

**Files:**
- Modify: `devblog-ui/src/app/pages/comment-list/comment-list.component.ts`
- Modify: `devblog-ui/src/app/pages/comment-list/comment-list.component.html`

**Interfaces:**
- Consumes: `TuiButton` from `@taiga-ui/core` (installed Task 1).
- No changes to `CommentListComponent` class members (`comments`, `page`, `pageSize`, `totalPages`, `previousPage()`, `nextPage()`).

- [ ] **Step 1: Add Taiga UI imports to `comment-list.component.ts`**

Current `imports` array in `devblog-ui/src/app/pages/comment-list/comment-list.component.ts`:
```typescript
imports: [RouterLink, CommonModule],
```

Replace with:
```typescript
imports: [RouterLink, CommonModule, TuiButton],
```

And add the import statement at the top of the file, after the existing `CommentService` import:
```typescript
import { TuiButton } from '@taiga-ui/core';
```

- [ ] **Step 2: Rewrite `comment-list.component.html`**

Current content:
```html
<h1 class="mb-4">Yorumlar</h1>
<div class="list-group mb-4">
  @for (comment of comments; track comment.id) {
    <div class="list-group-item">
      <p class="mb-1">{{ comment.body }}</p>
      <small class="text-muted">
        <strong>{{ comment.authorName }}</strong> —
        {{ comment.createdAt | date:'short' }} —
        <a [routerLink]="['/posts', comment.postSlug]">{{ comment.postTitle }}</a>
      </small>
    </div>
  }
</div>

<div class="d-flex justify-content-between align-items-center">
  <button class="btn btn-secondary" (click)="previousPage()" [disabled]="page <= 1">Önceki</button>
  <span>Sayfa {{ page }} / {{ totalPages }}</span>
  <button class="btn btn-secondary" (click)="nextPage()" [disabled]="page >= totalPages">Sonraki</button>
</div>
```

Replace with:
```html
<h1>Yorumlar</h1>
<div class="comment-list">
  @for (comment of comments; track comment.id) {
    <div class="comment-card">
      <p>{{ comment.body }}</p>
      <small class="comment-meta">
        <strong>{{ comment.authorName }}</strong> —
        {{ comment.createdAt | date:'short' }} —
        <a [routerLink]="['/posts', comment.postSlug]">{{ comment.postTitle }}</a>
      </small>
    </div>
  }
</div>

<div class="pagination">
  <button appearance="secondary" tuiButton (click)="previousPage()" [disabled]="page <= 1">Önceki</button>
  <span>Sayfa {{ page }} / {{ totalPages }}</span>
  <button appearance="secondary" tuiButton (click)="nextPage()" [disabled]="page >= totalPages">Sonraki</button>
</div>
```

- [ ] **Step 3: Add layout styles for the comment list**

Add a `styles` property to the `@Component` decorator in `comment-list.component.ts` (after `templateUrl: './comment-list.component.html'`):
```typescript
  templateUrl: './comment-list.component.html',
  styles: `
    .comment-list {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      margin-bottom: 1.5rem;
    }
    .comment-card {
      border: 1px solid var(--tui-border-normal);
      border-radius: var(--tui-radius-l);
      padding: 0.75rem 1rem;
    }
    .comment-meta {
      color: var(--tui-text-secondary);
    }
    .pagination {
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
  `
```

- [ ] **Step 4: Verify the build compiles**

Run from `devblog-ui/`:
```
npm run build
```
Expected: build succeeds with no errors.

- [ ] **Step 5: Commit**

```bash
git add devblog-ui/src/app/pages/comment-list/comment-list.component.ts devblog-ui/src/app/pages/comment-list/comment-list.component.html
git commit -m "feat: yorum listesini Taiga UI bileşenleriyle yeniden tasarla"
```

---

### Task 7: Manual end-to-end verification

**Files:** none (verification only)

**Interfaces:**
- Consumes: the fully redesigned app from Tasks 1-6.

- [ ] **Step 1: Start the dev server**

Run from `devblog-ui/`:
```
npm start
```
Expected: server starts on `http://localhost:4200` with no compile errors.

- [ ] **Step 2: Check the login page**

Navigate to `http://localhost:4200/login`. Confirm: dark-themed page, nav bar with Posts/Comments/Login icons at top, username/password fields render as Taiga UI text fields, "Login" button uses Taiga UI primary styling. Submit invalid credentials and confirm the error renders as a red (`negative`) `tui-notification` banner, not a plain Bootstrap alert.

- [ ] **Step 3: Check the post list page**

Navigate to `http://localhost:4200/posts`. Confirm: posts render as bordered Taiga UI cards, "Beğen" buttons use Taiga UI outline button styling with a thumbs-up icon and still increment the like count on click, "Önceki"/"Sonraki" pagination buttons work and disable correctly at page boundaries.

- [ ] **Step 4: Check the post detail page**

Click into a post. Confirm: like button still works and switches to "Beğenildi" after liking, comment form fields render as Taiga UI text fields, submitting a comment shows the green (`positive`) `tui-notification` success banner and the new comment appears in the list.

- [ ] **Step 5: Check the comments page**

Navigate to `http://localhost:4200/comments`. Confirm: comments render as bordered Taiga UI cards with working links back to their post, pagination buttons work.

- [ ] **Step 6: Confirm no Bootstrap classes remain**

Run from `devblog-ui/`:
```
grep -rn "class=\"[^\"]*\(btn-\|list-group\|form-control\|navbar\|alert-\|container\|mb-\|d-flex\)" src/app
```
Expected: no matches.

- [ ] **Step 7: Stop the dev server**

Stop the `npm start` process (Ctrl+C or close the background task).
