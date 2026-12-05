using System.Reflection;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

using PromptToPixels.Data.Persistence;
using PromptToPixels.Data.Tests.Scratch;

using Xunit;

namespace PromptToPixels.Data.Tests.Persistence;

/// <summary>
/// Tests the concurrency token in the context's model: the property Job.Xmin, its column name, its token flag, its
/// value generation, and that no other entity carries a token.
/// </summary>
/// <remarks>
/// Interview angle: pinning what a provider convention does, instead of trusting a one-line configuration. The mapping
/// is a single IsRowVersion() call with no column name and no column type, so neither the column name nor the value
/// generation is written anywhere in this repository. These tests read them back from the built model, so a package
/// update that changed either one fails here, before any save. The context is built from the fixture's connection
/// string, and no test here sends a query.
/// </remarks>
public class JobTokenModelTests(SchemaDatabaseFixture fixture) : IClassFixture<SchemaDatabaseFixture>
{
    // The fixture's database. InitializeAsync sets it before the first test of this class runs, and when that fails,
    // every test fails before this property is read. So the null-forgiving operator states a fact here.
    private string ConnectionString => fixture.Database!.ConnectionString;

    // Proves, by reflection, that Job has a public instance property Xmin of type uint with a public getter and a public
    // setter.
    [Fact]
    public void Xmin_Reflection_IsPublicUintWithGetterAndSetter()
    {
        PropertyInfo? property = typeof(Job).GetProperty("Xmin", BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(property);
        Assert.Equal(typeof(uint), property.PropertyType);
        Assert.True(property.GetMethod?.IsPublic);
        Assert.True(property.SetMethod?.IsPublic);
    }

    // Proves the model maps Job.Xmin to the column xmin, although the mapping names no column.
    [Fact]
    public void Xmin_ColumnName_IsXmin()
    {
        using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);

        Assert.Equal("xmin", XminProperty(context).GetColumnName());
    }

    // Proves the model marks Job.Xmin as a concurrency token.
    [Fact]
    public void Xmin_IsConcurrencyToken_IsTrue()
    {
        using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);

        Assert.True(XminProperty(context).IsConcurrencyToken);
    }

    // Proves the model marks Job.Xmin as generated on add and on update. JobTokenSaveTests shows what that means on a
    // save: the entity holds the row's new value after an insert and after an update.
    [Fact]
    public void Xmin_ValueGenerated_IsOnAddOrUpdate()
    {
        using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);

        Assert.Equal(ValueGenerated.OnAddOrUpdate, XminProperty(context).ValueGenerated);
    }

    // Proves the entity type Job has exactly one property that is a concurrency token, so no generated property became
    // one too.
    [Fact]
    public void Job_ConcurrencyTokens_AreExactlyOne()
    {
        using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);

        IEntityType? entity = context.Model.FindEntityType(typeof(Job));

        Assert.NotNull(entity);
        Assert.Equal(1, entity.GetProperties().Count(property => property.IsConcurrencyToken));
    }

    // Proves the entity types JobStage and JobEvent have no property that is a concurrency token: only the job row
    // carries one.
    [Theory]
    [InlineData(typeof(JobStage))]
    [InlineData(typeof(JobEvent))]
    public void StageAndEvent_ConcurrencyTokens_AreNone(Type entityClass)
    {
        using PromptToPixelsDbContext context = PersistenceRows.CreateContext(ConnectionString);

        IEntityType? entity = context.Model.FindEntityType(entityClass);

        Assert.NotNull(entity);
        Assert.Equal(0, entity.GetProperties().Count(property => property.IsConcurrencyToken));
    }

    // Returns the model's property Xmin of the entity type Job, or fails when either is missing.
    private static IProperty XminProperty(PromptToPixelsDbContext context)
    {
        IEntityType? entity = context.Model.FindEntityType(typeof(Job));
        Assert.NotNull(entity);
        IProperty? property = entity.FindProperty("Xmin");
        Assert.NotNull(property);
        return property;
    }
}
