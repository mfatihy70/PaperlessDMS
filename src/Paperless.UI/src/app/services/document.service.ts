import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, Subject, tap } from 'rxjs';

export interface DocumentItem {
  id: number;
  title: string;
  fileName: string;
  contentType: string;
  fileSizeBytes: number;
  createdAt: string;
  categoryId?: number | null;
  categoryName?: string;
  hasFile: boolean;
}

/** A ranked search match with an optional excerpt from the recognized document text. */
export interface DocumentSearchHit {
  document: DocumentItem;
  score: number;
  snippet?: string | null;
}

/** Search may be partial while recently uploaded documents are still being indexed. */
export interface DocumentSearchResult {
  items: DocumentSearchHit[];
  isPartial: boolean;
}

export interface DocumentTextResult {
  text: string;
  hasText: boolean;
}

export interface CategoryItem {
  id: number;
  name: string;
  description?: string;
}

export const MAX_DOCUMENT_SIZE_BYTES = 25 * 1024 * 1024;

export interface CreateCategoryDto {
  name: string;
  description?: string;
}

export interface UpdateCategoryDto {
  name: string;
  description?: string;
}

export interface DataChangeEvent {
  entity: 'document' | 'category';
  action: 'created' | 'updated' | 'deleted';
}

@Injectable({
  providedIn: 'root',
})
export class DocumentService {
  private readonly docsUrl = '/api/documents';
  private readonly catsUrl = '/api/categories';
  private readonly dataChangedSubject = new Subject<DataChangeEvent>();
  /** Signals successful mutations so views such as navbar search can refresh their results. */
  readonly dataChanged$ = this.dataChangedSubject.asObservable();

  constructor(private http: HttpClient) {}

  // Documents
  getDocuments(): Observable<DocumentItem[]> {
    return this.http.get<DocumentItem[]>(this.docsUrl);
  }

  getDocumentById(id: number): Observable<DocumentItem> {
    return this.http.get<DocumentItem>(`${this.docsUrl}/${id}`);
  }

  /** Searches indexed OCR text, titles, and filenames through the REST search endpoint. */
  searchDocuments(query: string, pageSize = 10): Observable<DocumentSearchResult> {
    return this.http.get<DocumentSearchResult>(`${this.docsUrl}/search`, {
      params: { q: query, pageSize: String(pageSize) },
    });
  }

  getDocumentText(id: number): Observable<DocumentTextResult> {
    return this.http.get<DocumentTextResult>(`${this.docsUrl}/${id}/text`);
  }

  uploadDocument(file: File, categoryId: number | null): Observable<DocumentItem> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    if (categoryId !== null) {
      formData.append('categoryId', String(categoryId));
    }
    return this.http
      .post<DocumentItem>(this.docsUrl, formData)
      .pipe(tap(() => this.notifyDataChanged({ entity: 'document', action: 'created' })));
  }

  updateDocument(id: number, file: File | null, categoryId: number | null): Observable<void> {
    const formData = new FormData();
    if (file) {
      formData.append('file', file, file.name);
    }
    formData.append('categoryId', categoryId === null ? '' : String(categoryId));
    return this.http
      .put<void>(`${this.docsUrl}/${id}`, formData)
      .pipe(tap(() => this.notifyDataChanged({ entity: 'document', action: 'updated' })));
  }

  deleteDocument(id: number): Observable<void> {
    return this.http
      .delete<void>(`${this.docsUrl}/${id}`)
      .pipe(tap(() => this.notifyDataChanged({ entity: 'document', action: 'deleted' })));
  }

  // Categories
  getCategories(): Observable<CategoryItem[]> {
    return this.http.get<CategoryItem[]>(this.catsUrl);
  }

  createCategory(cat: CreateCategoryDto): Observable<CategoryItem> {
    return this.http
      .post<CategoryItem>(this.catsUrl, cat)
      .pipe(tap(() => this.notifyDataChanged({ entity: 'category', action: 'created' })));
  }

  updateCategory(id: number, cat: UpdateCategoryDto): Observable<void> {
    return this.http
      .put<void>(`${this.catsUrl}/${id}`, cat)
      .pipe(tap(() => this.notifyDataChanged({ entity: 'category', action: 'updated' })));
  }

  deleteCategory(id: number): Observable<void> {
    return this.http
      .delete<void>(`${this.catsUrl}/${id}`)
      .pipe(tap(() => this.notifyDataChanged({ entity: 'category', action: 'deleted' })));
  }

  private notifyDataChanged(event: DataChangeEvent): void {
    this.dataChangedSubject.next(event);
  }
}
