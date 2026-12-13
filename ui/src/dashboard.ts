import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { Subject, catchError, debounceTime, of, switchMap } from 'rxjs';
import { CATS, Category, DOCS, Doc, message } from './api';

@Component({
  imports: [FormsModule, DatePipe, DecimalPipe],
  template: `
  @if (error()) { <div class="alert alert-danger" role="alert">{{ error() }}</div> }
  <div class="row g-4 mb-4">
    <div class="col-md-7"><div class="card shadow-sm border-0 h-100"><form class="card-body" (ngSubmit)="upload(picker)">
      <h5>Upload document</h5>
      <input #picker type="file" accept="application/pdf" class="form-control mb-2" (change)="pick(picker)" aria-label="PDF file">
      <input name="title" [(ngModel)]="title" maxlength="200" class="form-control mb-2" placeholder="Title (optional)">
      <select name="category" [(ngModel)]="categoryId" class="form-select mb-3" aria-label="Category">
        <option [ngValue]="null">Unassigned</option>
        @for (c of categories(); track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
      </select>
      <button class="btn btn-primary" [disabled]="!file">Upload</button>
    </form></div></div>
    <div class="col-md-5"><div class="card shadow-sm border-0 h-100"><div class="card-body">
      <h5>Categories</h5>
      <form class="mb-3" (ngSubmit)="saveCategory()">
        <input name="name" [(ngModel)]="edit.name" required maxlength="100" class="form-control form-control-sm mb-2" placeholder="Name, e.g. Invoices">
        <input name="description" [(ngModel)]="edit.description" class="form-control form-control-sm mb-2" placeholder="Description">
        <button class="btn btn-sm btn-outline-primary" [disabled]="!edit.name.trim()">{{ edit.id ? 'Save category' : 'Add category' }}</button>
      </form>
      @for (c of categories(); track c.id) {
        <div class="d-flex align-items-center border rounded p-2 mb-2">
          <div class="me-auto"><strong>{{ c.name }}</strong> <small class="text-muted">{{ c.description }}</small></div>
          <button class="btn btn-sm btn-link" (click)="startEdit(c)" aria-label="Edit"><i class="bi bi-pencil"></i></button>
          <button class="btn btn-sm btn-link text-danger" (click)="deleteCategory(c)" aria-label="Delete"><i class="bi bi-trash"></i></button>
        </div>
      }
    </div></div></div>
  </div>
  <div class="card shadow-sm border-0"><div class="card-body">
    <div class="d-flex flex-wrap gap-2 mb-3">
      <h5 class="me-auto">Documents</h5>
      <input type="search" class="form-control w-auto" [(ngModel)]="term" (ngModelChange)="load()" placeholder="Search text, title, file">
      <select class="form-select w-auto" [(ngModel)]="filter" aria-label="Filter by category">
        <option [ngValue]="null">All categories</option>
        @for (c of categories(); track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
      </select>
    </div>
    <div class="table-responsive"><table class="table table-hover align-middle">
      <thead><tr><th>Title</th><th>File name</th><th>Category</th><th>Size</th><th>Uploaded</th><th></th></tr></thead>
      <tbody>
        @for (d of docs(); track d.id) {
          @if (filter === null || d.categoryId === filter) {
            <tr (click)="open(d)">
              <td class="fw-semibold text-primary">{{ d.title }}</td><td>{{ d.fileName }}</td>
              <td><span class="badge text-bg-light border">{{ d.category?.name ?? 'Unassigned' }}</span></td>
              <td>{{ d.size / 1024 | number: '1.0-1' }} KB</td><td>{{ d.uploadedAt | date: 'short' }}</td>
              <td class="text-end text-nowrap" (click)="$event.stopPropagation()">
                <a class="btn btn-sm btn-outline-primary me-2" [href]="'/api/documents/' + d.id + '/file?download=true'" aria-label="Download"><i class="bi bi-download"></i></a>
                <button class="btn btn-sm btn-outline-danger" (click)="remove(d)" aria-label="Delete"><i class="bi bi-trash"></i></button>
              </td>
            </tr>
          }
        } @empty { <tr><td colspan="6" class="text-center text-muted">No documents found.</td></tr> }
      </tbody>
    </table></div>
  </div></div>`,
})
export class Dashboard {
  private http = inject(HttpClient);
  private router = inject(Router);
  private query = new Subject<void>();
  docs = signal<Doc[]>([]);
  categories = signal<Category[]>([]);
  error = signal('');
  title = ''; term = '';
  categoryId: number | null = null;
  filter: number | null = null;
  file: File | null = null;
  edit: { id?: number; name: string; description?: string } = { name: '' };
  private fail = { error: (e: any) => this.error.set(message(e)) };

  constructor() {
    // Search as you type: wait for a pause, and drop answers to outdated requests
    this.query.pipe(
      debounceTime(250),
      switchMap(() => {
        const q = this.term.trim();
        return this.http.get<Doc[]>(q ? `${DOCS}/search?q=${encodeURIComponent(q)}` : DOCS)
          .pipe(catchError(e => { this.error.set(message(e)); return of([]); }));
      }),
      takeUntilDestroyed(),
    ).subscribe(d => this.docs.set(d));
    this.load();
    this.loadCategories();
  }

  load() { this.query.next(); }
  loadCategories() { this.http.get<Category[]>(CATS).subscribe({ next: c => this.categories.set(c), ...this.fail }); }
  open(d: Doc) { this.router.navigate(['/documents', d.id]); }

  pick(input: HTMLInputElement) {
    const f = input.files?.[0];
    const ok = !!f && f.name.toLowerCase().endsWith('.pdf') && f.size > 0 && f.size <= 20 * 1024 * 1024;
    this.file = ok ? f! : null;
    this.error.set(f && !ok ? 'Choose a PDF of at most 20 MB.' : '');
  }

  upload(input: HTMLInputElement) {
    const data = new FormData();
    data.append('file', this.file!);
    data.append('title', this.title);
    if (this.categoryId !== null) data.append('categoryId', String(this.categoryId));
    this.http.post(DOCS, data).subscribe({
      next: () => { input.value = this.title = ''; this.file = null; this.error.set(''); this.load(); },
      ...this.fail,
    });
  }

  remove(d: Doc) {
    if (confirm(`Delete "${d.title}"?`)) this.http.delete(`${DOCS}/${d.id}`).subscribe({ next: () => this.load(), ...this.fail });
  }

  startEdit(c: Category) { this.edit = { ...c }; }
  saveCategory() {
    const request = this.edit.id ? this.http.put(`${CATS}/${this.edit.id}`, this.edit) : this.http.post(CATS, this.edit);
    request.subscribe({ next: () => { this.edit = { name: '' }; this.error.set(''); this.loadCategories(); this.load(); }, ...this.fail });
  }
  deleteCategory(c: Category) {
    if (confirm(`Delete category "${c.name}"?`))
      this.http.delete(`${CATS}/${c.id}`).subscribe({ next: () => { this.filter = null; this.loadCategories(); this.load(); }, ...this.fail });
  }
}
