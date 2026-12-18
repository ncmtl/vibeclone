using System.Reflection;
using System.Reflection.Emit;
using VibeClone.Services.Updates;

namespace VibeClone.Tests.Services.Updates;

public class UpdateSourceTests
{
    [Theory]
    [InlineData("https://git.example.org/owner/vibeclone", "https://git.example.org/owner/vibeclone")]
    [InlineData("  https://git.example.org/owner/vibeclone/  ", "https://git.example.org/owner/vibeclone")]
    [InlineData("https://git.example.org/owner/vibeclone.git", "https://git.example.org/owner/vibeclone")]
    [InlineData("https://git.example.org/owner/vibeclone.GIT/", "https://git.example.org/owner/vibeclone")]
    [InlineData("http://nas.local:3000/owner/vibeclone", "http://nas.local:3000/owner/vibeclone")]
    [InlineData("https://github.com/owner/vibeclone.git", "https://github.com/owner/vibeclone")]
    public void Normalize_RepositoryAddress(string value, string expected)
    {
        Assert.Equal(expected, UpdateSource.Normalize(value));
    }

    [Theory]
    [InlineData(@"\\nas\partage\vibeclone", @"\\nas\partage\vibeclone")]
    [InlineData(@"  \\nas\partage\vibeclone\  ", @"\\nas\partage\vibeclone")]
    [InlineData(@"D:\Mises à jour, VibeClone", @"D:\Mises à jour, VibeClone")]
    [InlineData(@"D:\depot.git", @"D:\depot.git")]
    [InlineData(@"D:\", @"D:\")]
    public void Normalize_Folder(string value, string expected)
    {
        Assert.Equal(expected, UpdateSource.Normalize(value));
        Assert.True(UpdateSource.IsFolder(expected));
    }

    [Theory]
    [InlineData("https://github.com/owner/vibeclone", true)]
    [InlineData("https://GitHub.com/owner/vibeclone", true)]
    [InlineData("https://git.example.org/owner/vibeclone", false)]
    [InlineData("http://nas.local:3000/owner/vibeclone", false)]
    [InlineData("https://git.example.org/github.com/vibeclone", false)]
    [InlineData(@"D:\github.com\vibeclone", false)]
    public void IsGitHub_FromTheServer(string address, bool expected)
    {
        Assert.Equal(expected, UpdateSource.IsGitHub(address));
    }

    [Fact]
    public void IsFolder_Repository_False()
    {
        Assert.False(UpdateSource.IsFolder("https://github.com/owner/vibeclone"));
    }

    [Theory]
    [InlineData(@"dossier\vibeclone")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("git.example.org/owner/vibeclone")]
    [InlineData("ftp://git.example.org/owner/vibeclone")]
    [InlineData("file:///C:/releases/owner/vibeclone")]
    [InlineData("https://git.example.org")]
    [InlineData("https://git.example.org/owner")]
    [InlineData("https://git.example.org/owner/vibeclone?tab=releases")]
    [InlineData("https://git.example.org/owner/vibeclone#readme")]
    [InlineData("ssh://git@git.example.org/owner/vibeclone.git")]
    public void Normalize_NeitherRepositoryNorFolder_Null(string? value)
    {
        Assert.Null(UpdateSource.Normalize(value));
    }

    [Fact]
    public void FromAssembly_MetadataSet_NormalizedAddress()
    {
        var assembly = AssemblyWith(new(UpdateSource.MetadataKey, "https://git.example.org/owner/vibeclone/"));

        Assert.Equal("https://git.example.org/owner/vibeclone", UpdateSource.FromAssembly(assembly));
    }

    [Fact]
    public void FromAssembly_OtherMetadataOnly_Null()
    {
        Assert.Null(UpdateSource.FromAssembly(AssemblyWith(new("Other", "https://git.example.org/owner/vibeclone"))));
    }

    [Fact]
    public void FromAssembly_InvalidAddress_Null()
    {
        Assert.Null(UpdateSource.FromAssembly(AssemblyWith(new(UpdateSource.MetadataKey, "pas une adresse"))));
    }

    [Fact]
    public void FromAssembly_ApplicationBuiltWithoutAddress_Null()
    {
        // dotnet build / dotnet test: no -p:UpdateAddress
        Assert.Null(UpdateSource.FromAssembly(typeof(UpdateSource).Assembly));
    }

    /// <summary>An in-memory assembly carrying one AssemblyMetadata attribute.</summary>
    private static Assembly AssemblyWith(AssemblyMetadataAttribute metadata)
    {
        var constructor = typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!;
        return AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("UpdateSourceTests" + Guid.NewGuid().ToString("N")),
            AssemblyBuilderAccess.Run, [new CustomAttributeBuilder(constructor, [metadata.Key, metadata.Value])]);
    }
}
