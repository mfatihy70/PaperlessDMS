import { HttpErrorResponse } from '@angular/common/http';
export interface Category { id: number; name: string; description?: string }
export interface Doc { id: string; title: string; fileName: string; size: number; uploadedAt: string; categoryId: number | null; category: Category | null }
export const DOCS = '/api/documents', CATS = '/api/categories';
export const message = (e: HttpErrorResponse) => e.error?.detail ?? 'Request failed. Please try again.';
