import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { of, Subject, throwError } from 'rxjs';
import {
  DataChangeEvent,
  DocumentItem,
  DocumentSearchResult,
  DocumentService,
} from '../../services/document.service';
import { Search } from './search';

describe('Search', () => {
  let component: Search;
  let fixture: ComponentFixture<Search>;
  let documentService: {
    searchDocuments: ReturnType<typeof vi.fn>;
    dataChanged$: Subject<DataChangeEvent>;
  };

  const document: DocumentItem = {
    id: 1,
    title: 'Agreement',
    fileName: 'agreement.pdf',
    contentType: 'application/pdf',
    fileSizeBytes: 1024,
    createdAt: '2026-01-01',
    hasFile: true,
  };
  const results: DocumentSearchResult = {
    items: [{ document, score: 1.2, snippet: 'Hello from the document body' }],
    isPartial: false,
  };

  afterEach(() => {
    vi.useRealTimers();
  });

  beforeEach(async () => {
    documentService = {
      searchDocuments: vi.fn().mockReturnValue(of({ items: [], isPartial: false })),
      dataChanged$: new Subject<DataChangeEvent>(),
    };

    await TestBed.configureTestingModule({
      imports: [Search],
      providers: [provideRouter([]), { provide: DocumentService, useValue: documentService }],
    }).compileComponents();

    fixture = TestBed.createComponent(Search);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  function searchFor(term: string): void {
    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = term;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('searches recognized document content and shows results even when the file name does not match', () => {
    documentService.searchDocuments.mockReturnValue(of(results));

    searchFor('Hello');

    expect(documentService.searchDocuments).toHaveBeenCalledWith('Hello');
    const result = fixture.nativeElement.querySelector('.search-results a') as HTMLAnchorElement;
    expect(result.textContent).toContain('agreement.pdf');
    expect(result.textContent).toContain('Hello from the document body');
    expect(result.getAttribute('href')).toBe('/documents/1');
  });

  it('passes short prefix queries to the backend without filtering them locally', () => {
    documentService.searchDocuments.mockReturnValue(
      of({
        ...results,
        items: [
          {
            ...results.items[0],
            document: { ...document, title: 'aimjourney', fileName: 'aimjourney.pdf' },
          },
        ],
      }),
    );

    searchFor('ai');

    expect(documentService.searchDocuments).toHaveBeenCalledWith('ai');
    expect(fixture.nativeElement.textContent).toContain('aimjourney.pdf');
  });

  it('refreshes after upload when OCR has not yet been queued', async () => {
    vi.useFakeTimers();
    searchFor('Hello');
    documentService.searchDocuments
      .mockReturnValueOnce(of({ items: [], isPartial: false }))
      .mockReturnValueOnce(of(results));

    documentService.dataChanged$.next({ entity: 'document', action: 'created' });
    fixture.detectChanges();

    expect(component.isRefreshing()).toBe(true);
    expect(component.results()).toEqual([]);
    await vi.advanceTimersByTimeAsync(1000);
    fixture.detectChanges();

    expect(documentService.searchDocuments).toHaveBeenCalledTimes(3);
    expect(component.results().map((hit) => hit.document.id)).toEqual([1]);
    expect(component.isRefreshing()).toBe(false);
  });

  it('refreshes partial results until indexing completes', async () => {
    vi.useFakeTimers();
    documentService.searchDocuments
      .mockReturnValueOnce(of({ items: [], isPartial: true }))
      .mockReturnValueOnce(of(results));

    searchFor('Hello');

    expect(component.isPartial()).toBe(true);
    await vi.advanceTimersByTimeAsync(1000);
    fixture.detectChanges();

    expect(documentService.searchDocuments).toHaveBeenCalledTimes(2);
    expect(component.isPartial()).toBe(false);
    expect(component.results().map((hit) => hit.document.id)).toEqual([1]);
  });

  it('clears results when the search term is cleared', () => {
    documentService.searchDocuments.mockReturnValue(of(results));
    searchFor('Hello');
    searchFor('');

    expect(component.results()).toEqual([]);
    expect(documentService.searchDocuments).toHaveBeenCalledTimes(1);
  });

  it('shows an error when the search service is unavailable', () => {
    documentService.searchDocuments.mockReturnValue(throwError(() => new Error('offline')));

    searchFor('Hello');

    expect(component.errorMessage()).toBe('Search is unavailable. Please try again.');
    expect(fixture.nativeElement.textContent).toContain('Search is unavailable. Please try again.');
  });
});
