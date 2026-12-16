import { EMPTY, expand, Observable, reduce } from 'rxjs';

export const MAX_PAGE_SIZE = 100;

export interface Page<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
}

export function fetchAllPages<T>(
  fetchPage: (page: number) => Observable<Page<T>>,
): Observable<T[]> {
  return fetchPage(1).pipe(
    expand((result) =>
      result.page * result.pageSize < result.total && result.items.length > 0
        ? fetchPage(result.page + 1)
        : EMPTY,
    ),
    reduce((items, result) => [...items, ...result.items], [] as T[]),
  );
}
