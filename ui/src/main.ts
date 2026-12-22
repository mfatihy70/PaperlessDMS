import { Component } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { bootstrapApplication } from '@angular/platform-browser';
import { RouterLink, RouterOutlet, provideRouter } from '@angular/router';
import { Dashboard } from './dashboard';
import { Detail } from './detail';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink],
  template: `
    <nav class="navbar bg-white border-bottom shadow-sm mb-4"><div class="container">
      <a class="navbar-brand fw-bold text-primary" routerLink="/"><i class="bi bi-file-earmark-text"></i> Paperless DMS</a>
    </div></nav>
    <main class="container pb-4"><router-outlet /></main>`,
})
class App {}

bootstrapApplication(App, {
  providers: [provideHttpClient(), provideRouter([{ path: '', component: Dashboard }, { path: 'documents/:id', component: Detail }])],
}).catch(console.error);
