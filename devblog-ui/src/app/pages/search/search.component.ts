import { ChangeDetectorRef, Component, inject, OnInit } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TuiTextfield, TuiInput, TuiLabel, TuiButton } from '@taiga-ui/core';
import { PostService, PostSummary } from '../../services/post.service';

@Component({
  selector: 'app-search',
  standalone: true,
  imports: [RouterLink, CommonModule, FormsModule, TuiTextfield, TuiInput, TuiLabel, TuiButton],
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
    .search-form tui-textfield {
      flex: 1;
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
