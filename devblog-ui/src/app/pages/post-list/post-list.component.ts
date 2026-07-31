import { ChangeDetectorRef, Component, inject, OnInit } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PostService, PostSummary } from '../../services/post.service';
import { TuiButton, TuiIcon, TuiTextfield, TuiInput, TuiLabel } from '@taiga-ui/core';

@Component({
  selector: 'app-post-list',
  standalone: true,
  imports: [RouterLink, CommonModule, FormsModule, TuiButton, TuiIcon, TuiTextfield, TuiInput, TuiLabel],
  templateUrl: './post-list.component.html',
  styles: `
    .search-entry {
      display: flex;
      gap: 0.75rem;
      align-items: flex-end;
      max-width: 480px;
      margin-bottom: 1rem;
    }
    .search-entry tui-textfield {
      flex: 1;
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
    .comment-count-badge {
      display: inline-flex;
      align-items: center;
      gap: 0.25rem;
      margin-left: 0.75rem;
      color: var(--tui-text-secondary);
    }
    .pagination {
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
  `
})
export class PostListComponent implements OnInit {
  private postService = inject(PostService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);
    private cdr = inject(ChangeDetectorRef);
  posts: PostSummary[] = [];
  page = 1;
  pageSize = 10;
  totalPages = 0;
  likingSlugs = new Set<string>();
  searchInput = '';

  ngOnInit() {
    this.route.queryParamMap.subscribe((params) => {
      const parsedPage = parseInt(params.get('page') ?? '1', 10);
      this.page = Number.isNaN(parsedPage) || parsedPage < 1 ? 1 : parsedPage;
      this.loadPosts();
    });
  }

  onSearchSubmit() {
    if (this.searchInput.trim().length === 0) {
      return;
    }
    this.router.navigate(['/search'], { queryParams: { q: this.searchInput } });
  }

  loadPosts() {
    this.postService.getPosts(this.page, this.pageSize).subscribe((result) => {
      this.posts = result.items;
      this.totalPages = result.totalPages;
      this.cdr.detectChanges(); //bu satır, değişiklikleri algılamak ve bileşeni güncellemek için ChangeDetectorRef kullanır
    });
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

  likePost(post: PostSummary) {
    if (this.likingSlugs.has(post.slug)) {
      return;
    }
    this.likingSlugs.add(post.slug);
    this.postService.likePost(post.slug).subscribe({
      next: (result) => {
        post.likeCount = result.likeCount;
        this.likingSlugs.delete(post.slug);
        this.cdr.detectChanges();
      },
      error: () => {
        this.likingSlugs.delete(post.slug);
        this.cdr.detectChanges();
      }
    });
  }
}
