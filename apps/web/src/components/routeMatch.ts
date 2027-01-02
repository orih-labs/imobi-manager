export function isRouteActive(pathname: string, itemKey: string): boolean {
  return itemKey === '/'
    ? pathname === '/'
    : pathname === itemKey || pathname.startsWith(`${itemKey}/`);
}
