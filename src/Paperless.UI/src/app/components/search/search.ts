import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterModule } from '@angular/router';
import {
  EMPTY,
  Subject,
  catchError,
  expand,
  finalize,
  map,
  merge,
  switchMap,
  tap,
  timer,
} from 'rxjs';
import { DocumentSearchHit, DocumentService } from '../../services/document.service';

@Component({
  standalone: true,
  imports: [RouterModule],
  selector: 'app-search',
  styleUrl: './search.scss',
  templateUrl: './search.html',
})
export class Search implements OnInit {
  private readonly destroyRef = inject(DestroyRef);
  private readonly searchQueries = new Subject<string>();
  readonly results = signal<DocumentSearchHit[]>([]);
  readonly searchTerm = signal('');
  readonly errorMessage = signal('');
  readonly isSearching = signal(false);
  readonly isRefreshing = signal(false);
  readonly isPartial = signal(false);

  constructor(private readonly api: DocumentService) {}

  ngOnInit(): void {
    merge(
      this.searchQueries.pipe(map((query) => ({ query, refreshForUpload: false }))),
      this.api.dataChanged$.pipe(
        map((change) => ({
          query: this.searchTerm().trim(),
          refreshForUpload: change.entity === 'document' && change.action !== 'deleted',
        })),
      ),
    )
      .pipe(
        switchMap(({ query, refreshForUpload }) => {
          if (!query) {
            this.results.set([]);
            this.errorMessage.set('');
            this.isSearching.set(false);
            this.isRefreshing.set(false);
            this.isPartial.set(false);
            return EMPTY;
          }

          this.isSearching.set(true);
          this.isRefreshing.set(refreshForUpload);
          this.errorMessage.set('');
          const existingDocumentIds = new Set(this.results().map((hit) => hit.document.id));
          return this.api.searchDocuments(query).pipe(
            expand((response, attempt) => {
              const hasNewMatch = response.items.some(
                (hit) => !existingDocumentIds.has(hit.document.id),
              );
              return (response.isPartial || (refreshForUpload && !hasNewMatch)) && attempt < 9
                ? timer(1000).pipe(switchMap(() => this.api.searchDocuments(query)))
                : EMPTY;
            }),
            tap((response) => {
              this.results.set(response.items);
              this.isPartial.set(response.isPartial);
              this.isSearching.set(false);
            }),
            catchError(() => {
              this.errorMessage.set('Search is unavailable. Please try again.');
              this.isSearching.set(false);
              return EMPTY;
            }),
            finalize(() => {
              this.isSearching.set(false);
              this.isRefreshing.set(false);
            }),
          );
        }),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe();
  }

  onSearch(event: Event): void {
    const query = (event.target as HTMLInputElement).value.trim();
    this.searchTerm.set(query);
    this.searchQueries.next(query);
  }

  clearSearch(): void {
    this.searchTerm.set('');
    this.searchQueries.next('');
  }
}
