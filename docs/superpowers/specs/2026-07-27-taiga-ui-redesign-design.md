# Frontend Redesign: Taiga UI Adoption

Date: 2026-07-27

## Goal

Replace Bootstrap with [Taiga UI](https://taiga-ui.dev/) across the entire `devblog-ui` Angular frontend. This is a visual/component-library swap only — no new pages, features, or backend changes.

## Scope

Files affected:
- `devblog-ui/package.json` — remove `bootstrap`, add Taiga UI packages
- `devblog-ui/src/styles.css` — replace Bootstrap import with Taiga UI theme/font imports
- `devblog-ui/src/app/app.component.ts` — nav shell rewritten with Taiga UI primitives, wrapped in `<tui-root>`
- `devblog-ui/src/app/pages/login/login.component.html`
- `devblog-ui/src/app/pages/post-list/post-list.component.html`
- `devblog-ui/src/app/pages/post-detail/post-detail.component.html`
- `devblog-ui/src/app/pages/comment-list/comment-list.component.html`

Component `.ts` files: no logic changes. Services (`PostService`, `AuthService`), routing, and backend are untouched.

## Out of scope

- No search UI (backend has `GET /posts/search` but frontend never surfaced it — not being added here)
- No "create post" admin UI (doesn't exist today, not being added)
- No light/dark theme toggle — dark theme only
- No route guards, interceptor changes, or other items listed as "Bilinen Borç" in CLAUDE.md

## Packages

Add: `@taiga-ui/core`, `@taiga-ui/kit`, `@taiga-ui/cdk`, `@taiga-ui/icons`, `@taiga-ui/styles` (version 5.17.0 — confirmed peer-compatible with Angular ≥19, project uses Angular 22). Peer deps `@ng-web-apis/*`, `@taiga-ui/event-plugins`, `@taiga-ui/polymorpheus`, `@taiga-ui/i18n` install automatically via npm.

Remove: `bootstrap` from `package.json` and its `@import` from `src/styles.css`.

## Global setup

- `src/styles.css`: import Taiga UI core styles + dark theme + Inter font, replacing the current `@import "bootstrap/dist/css/bootstrap.min.css";`.
- `app.component.ts`: template wraps the nav + `<router-outlet>` in `<tui-root>` (Taiga's required host component for theming/overlays). Dark theme applied via Taiga's theme mechanism (`data-tui-theme="dark"` attribute or `TUI_DARK_MODE` token, whichever is the current idiomatic approach in 5.17.0 — verified at implementation time).
- Nav bar: a styled `<header>` (not a literal Taiga component, since Taiga UI has no `tui-navbar`) using Taiga's color/typography CSS custom properties for the dark background and text. Brand link "DevBlog" plus three nav links (Posts, Comments, Login), each rendered with `tuiLink` and a matching icon from `@taiga-ui/icons` (list icon for Posts, message icon for Comments, user icon for Login).

## Component mapping

| Current (Bootstrap) | Replacement (Taiga UI) |
|---|---|
| `.btn` / `.btn-primary` / `.btn-outline-primary` / `.btn-secondary` | `tuiButton` directive, appearance variants (`primary`, `secondary`, outline via `appearance="outline"`) |
| `.form-control` + `.form-label` (input/textarea) | `tui-textfield` (kit) wrapping native `<input>`/`<textarea>`, with label |
| `.alert-danger` / `.alert-success` | `tui-notification` (kit), `status="error"` / `status="success"` |
| `.list-group` / `.list-group-item` (post cards, comment cards) | Hand-styled bordered block list using Taiga's elevation/border/spacing CSS variables (Taiga has no direct `list-group` equivalent) |
| Pagination buttons ("Önceki"/"Sonraki") + page indicator | `tuiButton` (secondary appearance) for prev/next; page text kept as plain text with Taiga typography tokens |
| `.text-muted`, `<small>` | Taiga secondary-text typography class/token |
| Like button (👍 with count) | `tuiButton` with icon slot + existing `[disabled]` binding, unchanged click handler |

## Behavior preservation

- All existing Angular logic (services, `[(ngModel)]` two-way bindings, `(click)`/`(ngSubmit)` handlers, `@if`/`@for` control flow) stays exactly as-is.
- `FormsModule` remains imported for template-driven forms; Taiga's `tui-textfield` is compatible with `ngModel`.
- No changes to `PostService`, `AuthService`, `authInterceptor`, or routing (`app.routes.ts`).

## Testing / verification

No automated frontend tests exist in this repo (per CLAUDE.md). Verification is manual: run `npm start`, visually confirm each of the 4 pages (login, post list, post detail, comment list) renders with Taiga UI components, dark theme applied, and all existing interactions (login, like, comment submit, pagination) still function.
