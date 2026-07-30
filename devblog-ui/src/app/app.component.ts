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
          <a tuiLink routerLink="/chat">
            <tui-icon icon="@tui.bot" />
            Chat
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
