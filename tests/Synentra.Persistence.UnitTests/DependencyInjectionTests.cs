using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Synentra.Application.Common.Messaging;
using Synentra.Application.Common.Persistence;
using Synentra.Application.Features.Approvals.Contracts;
using Synentra.Application.Features.Auditing.Contracts;
using Synentra.Application.Features.Executions.Contracts;
using Synentra.Application.Features.Invocations.Admission;
using Synentra.Application.Features.Invocations.Contracts;
using Synentra.Application.Features.Manifests.Contracts;
using Synentra.Application.Features.TaskGrants.Contracts;
using Synentra.Persistence.Features.Executions;
using Synentra.Persistence.Features.Security;
using Synentra.Persistence.Serialization;
using Synentra.Persistence.Transactions;

namespace Synentra.Persistence.UnitTests;

public class DependencyInjectionTests
{
    private static IServiceCollection Build() => new ServiceCollection().AddSynentraPersistence();

    [Fact]
    public void AddSynentraPersistence_ReturnsSameServiceCollection()
    {
        var services = new ServiceCollection();

        var result = services.AddSynentraPersistence();

        result.Should().BeSameAs(services);
    }

    [Fact]
    public void AddSynentraPersistence_OnEmptyCollection_DoesNotThrow()
    {
        var services = new ServiceCollection();

        services.Invoking(s => s.AddSynentraPersistence()).Should().NotThrow();
    }

    [Fact]
    public void AddSynentraPersistence_ReturnsServicesThatContainNoNullServiceDescriptors()
    {
        var services = Build();

        services.Should().OnlyContain(d => d.ServiceType != null);
    }

    [Fact]
    public void AddSynentraPersistence_RegistersEfUnitOfWork_AsScoped_ByConcreteType()
    {
        var descriptor = Build()
            .Should().ContainSingle(d => d.ServiceType == typeof(EfUnitOfWork)).Which;

        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().Be(typeof(EfUnitOfWork));
        descriptor.ImplementationFactory.Should().BeNull();
    }

    [Fact]
    public void AddSynentraPersistence_RegistersIUnitOfWork_AsScoped_ViaFactory()
    {
        var descriptor = Build()
            .Should().ContainSingle(d => d.ServiceType == typeof(IUnitOfWork)).Which;

        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().BeNull();
        descriptor.ImplementationFactory.Should().NotBeNull();
    }

    [Fact]
    public void AddSynentraPersistence_RegistersIDbContextScope_AsScoped_ViaFactory()
    {
        var descriptor = Build()
            .Should().ContainSingle(d => d.ServiceType == typeof(IDbContextScope)).Which;

        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().BeNull();
        descriptor.ImplementationFactory.Should().NotBeNull();
    }

    [Fact]
    public void AddSynentraPersistence_RegistersPayloadCodec_AsSingleton()
    {
        var descriptor = Build()
            .Should().ContainSingle(d => d.ServiceType == typeof(PayloadCodec)).Which;

        descriptor.Lifetime.Should().Be(ServiceLifetime.Singleton);
        descriptor.ImplementationType.Should().Be(typeof(PayloadCodec));
    }

    [Fact]
    public void AddSynentraPersistence_CalledTwice_DoesNotDuplicateTryAddRegistrations()
    {
        var services = new ServiceCollection();
        services.AddSynentraPersistence();
        services.AddSynentraPersistence();

        services.Should().ContainSingle(d => d.ServiceType == typeof(EfUnitOfWork));
        services.Should().ContainSingle(d => d.ServiceType == typeof(IUnitOfWork));
        services.Should().ContainSingle(d => d.ServiceType == typeof(IDbContextScope));
        services.Should().ContainSingle(d => d.ServiceType == typeof(PayloadCodec));
    }

    [Theory]
    [InlineData(typeof(IApprovalStore), "ApprovalStore")]
    [InlineData(typeof(IGrantStore), "GrantStore")]
    [InlineData(typeof(IInvocationStore), "InvocationStore")]
    [InlineData(typeof(IExecutionRecordStore), "ExecutionRecordStore")]
    [InlineData(typeof(IExecutionClaimStore), "ExecutionClaimStore")]
    [InlineData(typeof(IIdempotencyStore), "IdempotencyStore")]
    [InlineData(typeof(IAuditStore), "AuditStore")]
    [InlineData(typeof(IManifestStore), "ManifestStore")]
    [InlineData(typeof(IOutbox), "OutboxStore")]
    public void AddSynentraPersistence_RegistersStoreInterface_AsScoped_WithExpectedImplementation(
        Type serviceType, string expectedImplementationName)
    {
        var descriptor = Build()
            .Should().ContainSingle(d => d.ServiceType == serviceType).Which;

        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().NotBeNull(
            because: $"{serviceType.Name} is registered via AddScoped<I, Impl>()");
        descriptor.ImplementationType!.Name.Should().Be(expectedImplementationName);
    }

    [Theory]
    [InlineData(typeof(CredentialBindingStore))]
    [InlineData(typeof(SecretStateStore))]
    [InlineData(typeof(OutcomeEvidenceStore))]
    public void AddSynentraPersistence_RegistersConcreteStore_AsScoped(Type storeType)
    {
        var descriptor = Build()
            .Should().ContainSingle(d => d.ServiceType == storeType).Which;

        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().Be(storeType);
    }

    [Fact]
    public void AddSynentraPersistence_RegistersIOutcomeEvidenceStore_AsScoped_ViaFactory()
    {
        var descriptor = Build()
            .Should().ContainSingle(d => d.ServiceType == typeof(IOutcomeEvidenceStore)).Which;

        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationFactory.Should().NotBeNull();
    }

    [Fact]
    public void AddSynentraPersistence_RegistersIOutcomeEvidenceStore_AndConcreteStore_AsSeparateEntries()
    {
        var services = Build();

        services.Should().ContainSingle(d => d.ServiceType == typeof(IOutcomeEvidenceStore));
        services.Should().ContainSingle(d => d.ServiceType == typeof(OutcomeEvidenceStore));
    }

    [Fact]
    public void AddSynentraPersistence_CalledTwice_DocumentsDuplicateAddScopedRegistrations()
    {
        // The store registrations use AddScoped (not TryAddScoped). Calling the
        // extension twice therefore produces duplicate descriptors. This test
        // documents the current behavior; the last registration wins on resolve.
        var services = new ServiceCollection();
        services.AddSynentraPersistence();
        services.AddSynentraPersistence();

        services.Where(d => d.ServiceType == typeof(IApprovalStore))
                .Should().HaveCount(2);
        services.Where(d => d.ServiceType == typeof(OutcomeEvidenceStore))
                .Should().HaveCount(2);
    }

    [Fact]
    public void AddSynentraPersistence_RegistersEveryStoreInterfaceExactlyOnce()
    {
        var services = Build();
        var interfaces = new[]
        {
            typeof(IApprovalStore),
            typeof(IGrantStore),
            typeof(IInvocationStore),
            typeof(IExecutionRecordStore),
            typeof(IExecutionClaimStore),
            typeof(IIdempotencyStore),
            typeof(IAuditStore),
            typeof(IManifestStore),
            typeof(IOutbox),
            typeof(IOutcomeEvidenceStore),
        };

        foreach (var iface in interfaces)
        {
            services.Should().ContainSingle(d => d.ServiceType == iface,
                because: $"{iface.Name} must be registered exactly once");
        }
    }

    [Fact]
    public void AddSynentraPersistence_RegistersOnlyPayloadCodecAsSingleton()
    {
        var services = Build();

        var singletons = services
            .Where(d => d.Lifetime == ServiceLifetime.Singleton)
            .Select(d => d.ServiceType)
            .ToList();

        singletons.Should().BeEquivalentTo(new[] { typeof(PayloadCodec) });
    }
}