import { ChangeDetectorRef, Component, inject, OnInit } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { PostService, PostDetail } from '../../services/post.service';
import { TuiButton, TuiIcon, TuiTextfield, TuiInput, TuiLabel, TuiNotification } from '@taiga-ui/core';
import { TuiTextarea } from '@taiga-ui/kit';

@Component({
  selector: 'app-post-detail',
  standalone: true,
  imports: [CommonModule, FormsModule, TuiButton, TuiIcon, TuiTextfield, TuiInput, TuiLabel, TuiTextarea, TuiNotification],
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
})
export class PostDetailComponent implements OnInit {
  private route = inject(ActivatedRoute);
  private cdr = inject(ChangeDetectorRef);
  private postService = inject(PostService);

  post: PostDetail | null = null;
  commentAuthor = '';
  commentBody = '';
  submitted = false;
  isLiking = false;

  ngOnInit() {
    const slug = this.route.snapshot.paramMap.get('slug')!;
    this.postService.getPost(slug).subscribe(p => {
      this.post = p;
      this.cdr.detectChanges(); //bu satır, değişiklikleri algılamak ve bileşeni güncellemek için ChangeDetectorRef kullanır

    } );
  }

  submitComment() {
    if (!this.post) return;
    this.postService
      .addComment(this.post.slug, { authorName: this.commentAuthor, body: this.commentBody })
      .subscribe(() => {
        this.submitted = true;
        this.commentAuthor = '';
        this.commentBody = '';
        const slug = this.route.snapshot.paramMap.get('slug')!;
        this.postService.getPost(slug).subscribe(p => (this.post = p));
      });
  }

  likePost() {
    if (!this.post || this.isLiking || this.post.hasLiked) {
      return;
    }
    this.isLiking = true;
    this.postService.likePost(this.post.slug).subscribe({
      next: (result) => {
        if (this.post) {
          this.post.likeCount = result.likeCount;
          // Başarılı bir like çağrısından sonra (backend idempotent olduğu için
          // alreadyLiked true da olsa) kullanıcı artık bu post'u beğenmiş sayılır.
          this.post.hasLiked = true;
        }
        this.isLiking = false;
        this.cdr.detectChanges();
      },
      error: () => {
        this.isLiking = false;
        this.cdr.detectChanges();
      }
    });
  }
}
