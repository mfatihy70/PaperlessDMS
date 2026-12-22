import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { DomSanitizer } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { switchMap, takeWhile, timer } from 'rxjs';
import { CATS, Category, DOCS, Doc, message } from './api';

@Component({
  imports: [FormsModule, RouterLink, DatePipe],
  template: `
  <a routerLink="/" class="btn btn-link ps-0">Back to dashboard</a>
  @if (error()) { <div class="alert alert-danger" role="alert">{{ error() }}</div> }
  @if (doc(); as d) {
    <div class="card shadow-sm border-0 mb-4"><div class="card-body">
      <h4>{{ d.title }}</h4>
      <p class="text-muted">{{ d.fileName }}, uploaded {{ d.uploadedAt | date: 'medium' }}</p>
      <form class="d-flex flex-wrap gap-2" (ngSubmit)="save()">
        <input name="title" [(ngModel)]="title" required maxlength="200" class="form-control w-auto" aria-label="Title">
        <select name="category" [(ngModel)]="categoryId" class="form-select w-auto" aria-label="Category">
          <option [ngValue]="null">Unassigned</option>
          @for (c of categories(); track c.id) { <option [ngValue]="c.id">{{ c.name }}</option> }
        </select>
        <button class="btn btn-primary" [disabled]="!title.trim()">Save</button>
        <a class="btn btn-outline-primary" [href]="url + '/file?download=true'"><i class="bi bi-download"></i> Download</a>
      </form>
    </div></div>
    <div class="row g-4">
      <div class="col-lg-7"><h5>Preview</h5><iframe [src]="preview" title="PDF preview"></iframe></div>
      <div class="col-lg-5"><h5>Scanned text</h5>
        @if (text() === null) { <p class="text-muted"><span class="spinner-border spinner-border-sm"></span> OCR is still running</p> }
        @else { <pre class="bg-white border rounded p-3">{{ text() || 'No text was recognised.' }}</pre> }
      </div>
    </div>
  }`,
})
export class Detail {
  private http = inject(HttpClient);
  url = `${DOCS}/${inject(ActivatedRoute).snapshot.params['id']}`;
  // Safe to trust: a same-origin URL built from the document id
  preview = inject(DomSanitizer).bypassSecurityTrustResourceUrl(`${this.url}/file`);
  doc = signal<Doc | null>(null);
  categories = signal<Category[]>([]);
  text = signal<string | null>(null);
  error = signal('');
  title = '';
  categoryId: number | null = null;
  private fail = { error: (e: any) => this.error.set(message(e)) };

  constructor() {
    this.http.get<Category[]>(CATS).subscribe({ next: c => this.categories.set(c), ...this.fail });
    this.http.get<Doc>(this.url).subscribe({ next: d => this.show(d), ...this.fail });
    // Ask every 3 seconds until the workers have delivered the text
    timer(0, 3000).pipe(
      switchMap(() => this.http.get<{ text: string | null }>(`${this.url}/text`)),
      takeWhile(r => r.text === null, true),
      takeUntilDestroyed(),
    ).subscribe({ next: r => this.text.set(r.text), ...this.fail });
  }

  show(d: Doc) { this.title = d.title; this.categoryId = d.categoryId; this.doc.set(d); }
  save() {
    this.http.put<Doc>(this.url, { title: this.title, categoryId: this.categoryId })
      .subscribe({ next: d => { this.error.set(''); this.show(d); }, ...this.fail });
  }
}
