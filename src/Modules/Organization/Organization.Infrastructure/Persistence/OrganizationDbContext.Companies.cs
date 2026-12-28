using System.Reflection;
using BuildingBlocks.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence;

public sealed partial class OrganizationDbContext
{
    // A context constructed without request services is reserved for design-time, setup and tests.
    // Supplying an HTTP request always disables this bypass, even when DI missed ICompanyContext.
    private bool setupScope;
    internal bool IsSetup => (context is null || setupScope) && http?.HttpContext is null;
    public IDisposable BeginSetupScope()
    {
        if (http?.HttpContext is not null) throw new UnauthorizedAccessException("Setup bypass is unavailable during requests.");
        var previous = setupScope; setupScope = true;
        return new SetupScope(() => setupScope = previous);
    }
    private sealed class SetupScope(Action dispose) : IDisposable { public void Dispose() => dispose(); }
    private Guid[] ReadCompanyIds => context?.ReadCompanyIds.Where(context.CanReadCompany).Distinct().ToArray() ?? [];
    private readonly HashSet<Guid> transferCompanies = [];

    private void ConfigureCompanies(ModelBuilder model)
    {
        var company = model.Entity<Company>();
        company.Property(x => x.Code).HasMaxLength(30);
        company.Property(x => x.NormalizedCode).HasMaxLength(30);
        company.Property(x => x.LegalName).HasMaxLength(200);
        company.Property(x => x.DisplayName).HasMaxLength(100);
        company.Property(x => x.Address).HasMaxLength(500);
        company.Property(x => x.LogoUrl).HasMaxLength(300);
        company.Property(x => x.Country).HasMaxLength(2);
        company.Property(x => x.Currency).HasMaxLength(3);
        company.Property(x => x.TimeZone).HasMaxLength(100);
        company.Property(x => x.RowVersion).IsRowVersion();
        company.HasIndex(x => x.NormalizedCode).IsUnique();
        company.HasQueryFilter(x => IsSetup || ReadCompanyIds.Contains(x.Id));
        model.Entity<Person>().HasQueryFilter(x => IsSetup || Employees.Any(e => e.PersonId == x.Id));
        model.Entity<Employee>().HasOne<Person>().WithMany().HasForeignKey(x => x.PersonId).OnDelete(DeleteBehavior.NoAction);
        model.Entity<EmployeeAssignment>().Property(x => x.IsPrimary).HasDefaultValue(true);
        model.Entity<AuditEntry>().Property<Guid?>("CompanyId");
        model.Entity<AuditEntry>().HasQueryFilter(x => IsSetup || EF.Property<Guid?>(x, "CompanyId") != null && ReadCompanyIds.Contains(EF.Property<Guid>(x, "CompanyId")));

        var owned = model.Model.GetEntityTypes().Where(t => typeof(ICompanyOwned).IsAssignableFrom(t.ClrType)).ToArray();
        foreach (var type in owned)
        {
            var builder = model.Entity(type.ClrType);
            builder.Property<Guid>("CompanyId").IsConcurrencyToken();
            builder.HasOne(typeof(Company)).WithMany().HasForeignKey("CompanyId").OnDelete(DeleteBehavior.NoAction);
            typeof(OrganizationDbContext).GetMethod(nameof(SetCompanyFilter), BindingFlags.Instance | BindingFlags.NonPublic)!
                .MakeGenericMethod(type.ClrType).Invoke(this, [model]);
            foreach (var index in type.GetIndexes().Where(i => i.IsUnique && i.Properties.All(p => p.Name != "CompanyId")).ToArray())
            {
                var properties = new[] { type.FindProperty("CompanyId")! }.Concat(index.Properties).ToArray();
                var annotations = index.GetAnnotations().ToArray();
                type.RemoveIndex(index);
                var replacement = type.AddIndex(properties);
                replacement.IsUnique = true;
                foreach (var annotation in annotations) replacement.SetAnnotation(annotation.Name, annotation.Value);
            }
        }
        foreach (var type in owned)
        foreach (var fk in type.GetForeignKeys().Where(f => typeof(ICompanyOwned).IsAssignableFrom(f.PrincipalEntityType.ClrType)).ToArray())
        {
            var principalProperties = new[] { fk.PrincipalEntityType.FindProperty("CompanyId")! }.Concat(fk.PrincipalKey.Properties).ToArray();
            var key = fk.PrincipalEntityType.FindKey(principalProperties) ?? fk.PrincipalEntityType.AddKey(principalProperties);
            fk.SetProperties(new[] { type.FindProperty("CompanyId")! }.Concat(fk.Properties).ToArray(), key);
        }
    }

    private void SetCompanyFilter<T>(ModelBuilder model) where T : class, ICompanyOwned =>
        model.Entity<T>().HasQueryFilter(x => IsSetup || ReadCompanyIds.Contains(x.CompanyId));

    internal IDisposable AuthorizeTransfer(Guid source, Guid destination)
    {
        if (context is null || !context.CanManageEmployment(source) || !context.CanManageEmployment(destination) || context.CompanyId != source)
            throw new UnauthorizedAccessException("Transfer requires write authority in both companies and the source company context.");
        transferCompanies.Add(source); transferCompanies.Add(destination);
        return new TransferScope(transferCompanies);
    }
    private sealed class TransferScope(HashSet<Guid> companies) : IDisposable { public void Dispose() => companies.Clear(); }

    private bool CanWrite(Guid id) => IsSetup || context is not null && context.CanWriteCompany(id) &&
        (context.CompanyId == id || transferCompanies.Contains(id));

    internal Guid ResolveWriteCompanyId()
    {
        if (context?.CompanyId is Guid selected && (IsSetup || context.CanWriteCompany(selected))) return selected;
        if (IsSetup) return Company.DefaultId;
        throw new UnauthorizedAccessException("A validated company is required.");
    }

    private async Task ValidateCompanyWrites(CancellationToken ct)
    {
        ChangeTracker.DetectChanges();
        var changes = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        foreach (var entry in changes.Where(e => e.Entity is ICompanyOwned))
        {
            var row = (ICompanyOwned)entry.Entity;
            if (entry.State == EntityState.Added && row.CompanyId == Guid.Empty)
                row.CompanyId = context?.CompanyId ?? (IsSetup ? Company.DefaultId : throw new UnauthorizedAccessException("A validated company is required."));
            if (!CanWrite(row.CompanyId)) throw new UnauthorizedAccessException("Company write access denied.");
            if (entry.State != EntityState.Added)
            {
                var stored = await entry.GetDatabaseValuesAsync(ct);
                if (stored is null || stored.GetValue<Guid>("CompanyId") != row.CompanyId)
                    throw new UnauthorizedAccessException("Company ownership is immutable.");
            }
            if (!IsSetup && !await Companies.IgnoreQueryFilters().AnyAsync(c => c.Id == row.CompanyId && c.IsActive, ct))
                throw new InvalidOperationException("The company is inactive or missing.");
        }
        // Check actual stored principals as well as tracked ones: Find/Attach and IgnoreQueryFilters cannot bypass ownership.
        foreach (var entry in changes.Where(e => e.Entity is ICompanyOwned && e.State != EntityState.Deleted))
        foreach (var fk in entry.Metadata.GetForeignKeys().Where(f => typeof(ICompanyOwned).IsAssignableFrom(f.PrincipalEntityType.ClrType)))
        {
            var values = fk.Properties.Select(p => entry.Property(p.Name).CurrentValue).ToArray();
            if (values.Any(v => v is null)) continue;
            var primaryKey = fk.PrincipalEntityType.FindPrimaryKey()!;
            var keyNames = primaryKey.Properties.Select(p => p.Name).ToArray();
            var ids = primaryKey.Properties.Select(p => values[Array.FindIndex(fk.PrincipalKey.Properties.ToArray(), k => k.Name == p.Name)]).ToArray();
            var principal = await FindPrincipalAsync(fk.PrincipalEntityType.ClrType, keyNames, ids, ct);
            if (principal is not ICompanyOwned owner || owner.CompanyId != ((ICompanyOwned)entry.Entity).CompanyId || Entry(principal).State == EntityState.Deleted)
                throw new ArgumentException("A referenced record does not belong to this company.");
            if (Entry(principal).State != EntityState.Added)
            {
                var stored = await Entry(principal).GetDatabaseValuesAsync(ct);
                if (stored?.GetValue<Guid>("CompanyId") != owner.CompanyId)
                    throw new UnauthorizedAccessException("Referenced company ownership is invalid.");
            }
        }
        foreach (var entry in changes.Where(e => e.Entity is Company))
        {
            var company = (Company)entry.Entity;
            if (!IsSetup && (context is null || !context.CanManageCompany(company.Id)))
                throw new UnauthorizedAccessException("Company management access denied.");
            if (entry.State != EntityState.Deleted) company.Validate();
        }
        foreach (var entry in changes.Where(e => e.Entity is Person))
            if (entry.State != EntityState.Added || !IsSetup && context?.CompanyId is not Guid)
                throw new UnauthorizedAccessException("Shared person identities cannot be edited or deleted through a company.");
        foreach (var entry in changes.Where(e => e.Entity is Employee && e.State != EntityState.Deleted))
        {
            var employee = (Employee)entry.Entity;
            if (entry.State != EntityState.Added && entry.Property(nameof(Employee.PersonId)).IsModified)
                throw new InvalidOperationException("The shared person identity of an employment is immutable.");
            if (employee.PersonId == Guid.Empty)
            {
                var person = new Person(); Persons.Add(person); employee.PersonId = person.Id;
            }
            else if (entry.State == EntityState.Added && !IsSetup && !transferCompanies.Contains(employee.CompanyId))
            {
                // Linking a known person requires visibility of an existing employment in the selected company.
                if (!await Employees.AnyAsync(e => e.PersonId == employee.PersonId, ct))
                    throw new UnauthorizedAccessException("Linking a person requires an authorized employment operation.");
            }
        }
        foreach (var entry in changes.Where(e => e.Entity is Employee && e.State != EntityState.Deleted))
        {
            var employee = (Employee)entry.Entity;
            if (!IsSetup) employee.Validate();
            var others = await Employees.IgnoreQueryFilters().Where(e => e.CompanyId == employee.CompanyId && e.PersonId == employee.PersonId).ToListAsync(ct);
            if (others.Concat(ChangeTracker.Entries<Employee>().Where(e => e.State != EntityState.Deleted).Select(e => e.Entity)).DistinctBy(e => e.Id)
                .Any(e => e.Id != employee.Id && e.CompanyId == employee.CompanyId && e.PersonId == employee.PersonId &&
                    e.CurrentEmploymentStartDate <= (employee.SeparationDate ?? DateOnly.MaxValue) &&
                    employee.CurrentEmploymentStartDate <= (e.SeparationDate ?? DateOnly.MaxValue)))
                throw new InvalidOperationException("Employment periods for the same person and company cannot overlap.");
        }
        if (!IsSetup && changes.Any(e => e.Entity is AuditEntry && e.State != EntityState.Added))
            throw new UnauthorizedAccessException("Audit records are append-only.");
        if (changes.Any(e => e.Entity is EmployeeBiometricIdAssignment && e.State != EntityState.Added))
            throw new InvalidOperationException("Employee biometric ID history is append-only.");
        foreach (var entry in changes.Where(e => e.Entity is EmployeeBiometricIdAssignment && e.State == EntityState.Added))
            ((EmployeeBiometricIdAssignment)entry.Entity).Validate();
        foreach (var entry in changes.Where(e => e.Entity is AuditEntry && e.State == EntityState.Added))
            entry.Property(nameof(AuditEntry.CompanyId)).CurrentValue = context?.CompanyId ?? (IsSetup ? Company.DefaultId : null);
        await ValidateAssignmentPeriods(changes, ct);
    }

    private async Task<object?> FindPrincipalAsync(Type type, string[] keyNames, object?[] keyValues, CancellationToken ct)
    {
        var method = typeof(OrganizationDbContext).GetMethod(nameof(FindPrincipalCore), BindingFlags.Instance | BindingFlags.NonPublic)!
            .MakeGenericMethod(type);
        return await (Task<object?>)method.Invoke(this, [keyNames, keyValues, ct])!;
    }

    private async Task<object?> FindPrincipalCore<T>(string[] keyNames, object?[] keyValues, CancellationToken ct) where T : class
    {
        foreach (var entry in ChangeTracker.Entries<T>().Where(e => e.State != EntityState.Deleted))
            if (keyNames.Select(n => entry.Property(n).CurrentValue).SequenceEqual(keyValues)) return entry.Entity;
        var parameter = System.Linq.Expressions.Expression.Parameter(typeof(T), "x");
        System.Linq.Expressions.Expression? body = null;
        for (var i = 0; i < keyNames.Length; i++)
        {
            var property = System.Linq.Expressions.Expression.Property(parameter, keyNames[i]);
            var equal = System.Linq.Expressions.Expression.Equal(property,
                System.Linq.Expressions.Expression.Constant(keyValues[i], property.Type));
            body = body is null ? equal : System.Linq.Expressions.Expression.AndAlso(body, equal);
        }
        var predicate = System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(body!, parameter);
        return await Set<T>().IgnoreQueryFilters().FirstOrDefaultAsync(predicate, ct);
    }

    private async Task ValidateAssignmentPeriods(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry[] changes, CancellationToken ct)
    {
        foreach (var assignment in changes.Where(e => e.Entity is EmployeeAssignment && e.State != EntityState.Deleted).Select(e => (EmployeeAssignment)e.Entity))
        {
            assignment.Validate();
            var employee = await Employees.FindAsync([assignment.EmployeeId], ct) ?? throw new ArgumentException("Employee not found.");
            if (assignment.EffectiveFrom < employee.CurrentEmploymentStartDate ||
                employee.SeparationDate.HasValue && (assignment.EffectiveTo is null || assignment.EffectiveTo > employee.SeparationDate))
                throw new ArgumentException("Assignment dates must fall within the employment period.");
            var persisted = await EmployeeAssignments.IgnoreQueryFilters().Where(a => a.EmployeeId == assignment.EmployeeId).ToListAsync(ct);
            var all = persisted.Concat(ChangeTracker.Entries<EmployeeAssignment>().Where(e => e.State != EntityState.Deleted && e.Entity.EmployeeId == assignment.EmployeeId).Select(e => e.Entity)).DistinctBy(a => a.Id);
            if (all.Any(a => a.Id != assignment.Id && Entry(a).State != EntityState.Deleted &&
                (a.IsPrimary && assignment.IsPrimary || a.DepartmentId == assignment.DepartmentId && a.PositionId == assignment.PositionId) &&
                a.EffectiveFrom <= (assignment.EffectiveTo ?? DateOnly.MaxValue) && assignment.EffectiveFrom <= (a.EffectiveTo ?? DateOnly.MaxValue)))
                throw new InvalidOperationException("Primary or duplicate assignment periods cannot overlap.");
        }
    }

    private bool prepared;
    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        await ValidateCompanyWrites(ct);
        prepared = true;
        try { return await base.SaveChangesAsync(ct); } finally { prepared = false; }
    }
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        if (!prepared) await ValidateCompanyWrites(ct);
        foreach (var audit in ChangeTracker.Entries<AuditEntry>().Where(e => e.State == EntityState.Added))
            if (audit.Property("CompanyId").CurrentValue is null)
                audit.Property("CompanyId").CurrentValue = context?.CompanyId ?? (IsSetup ? Company.DefaultId : null);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }
    public override int SaveChanges() => SaveChangesAsync().GetAwaiter().GetResult();
    public override int SaveChanges(bool acceptAllChangesOnSuccess) => SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();
}
