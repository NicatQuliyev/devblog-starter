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
}
