import { TestBed } from '@angular/core/testing';
import { PaginationComponent } from './pagination.component';

describe('PaginationComponent', () => {
  function create(pageSize: number) {
    const fixture = TestBed.createComponent(PaginationComponent);
    fixture.componentRef.setInput('totalItems', 60);
    fixture.componentRef.setInput('pageIndex', 0);
    fixture.componentRef.setInput('pageSize', pageSize);
    fixture.componentRef.setInput('pageSizeOptions', [10, 20, 50, 100]);
    fixture.detectChanges();

    const select: HTMLSelectElement = fixture.nativeElement.querySelector('select');
    return { fixture, select };
  }

  it('shows the page size that is in use', () => {
    const { fixture, select } = create(20);
    expect(select.value).toBe('20');

    fixture.componentRef.setInput('pageSize', 50);
    fixture.detectChanges();
    expect(select.value).toBe('50');
  });

  it('reports the chosen page size', () => {
    const { fixture, select } = create(20);
    const chosen = vi.fn();
    fixture.componentInstance.pageSizeChange.subscribe(chosen);

    select.value = '10';
    select.dispatchEvent(new Event('change'));

    expect(chosen).toHaveBeenCalledExactlyOnceWith(10);
  });
});
