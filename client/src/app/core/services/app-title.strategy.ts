import { Injectable, inject } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';

@Injectable({ providedIn: 'root' })
export class AppTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const page = this.buildTitle(snapshot);
    const site = /^\/console(?![^/?#])/.test(snapshot.url) ? 'Operator Console' : 'Modular Shop';

    this.title.setTitle(page ? `${page} – ${site}` : site);
  }
}
