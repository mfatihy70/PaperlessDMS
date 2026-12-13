// EF Core implementation of IRepository<T>.
// SaveChangesAsync translates DbUpdateConcurrencyException and unique violations
// into ConflictException.
