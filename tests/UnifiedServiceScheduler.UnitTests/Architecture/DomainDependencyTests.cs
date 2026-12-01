using System.Reflection;
using System.Xml.Linq;

namespace UnifiedServiceScheduler.UnitTests.Architecture;

public class DomainDependencyTests
{
    [Fact]
    public void Domain_assembly_uses_only_the_base_class_library()
    {
        var references = Assembly.Load("UnifiedServiceScheduler.Domain").GetReferencedAssemblies();

        Assert.All(references, reference => Assert.StartsWith("System", reference.Name));
    }

    [Fact]
    public void Domain_project_declares_no_references()
    {
        var project = XDocument.Load(Path.Combine(
            RepositoryRoot(), "src", "UnifiedServiceScheduler.Domain", "UnifiedServiceScheduler.Domain.csproj"));

        var references = project.Descendants()
            .Where(element => element.Name.LocalName is "PackageReference" or "ProjectReference" or "FrameworkReference");

        Assert.Empty(references);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "UnifiedServiceScheduler.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
