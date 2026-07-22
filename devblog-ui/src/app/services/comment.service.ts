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
