using System.Xml.Linq;
using ClanIronSim;
using Xunit;

namespace HawkNet.Tests
{
    public class ClanIronSimProjectTests
    {
        /// <summary>Verifies that the simulation can be constructed independently of HawkNet types.</summary>
        [Fact]
        public void SimulationCanBeConstructedWithoutHawkNetTypes()
        {
            var simulation = new ClanIronSimulation(new ClanIronSimulationOptions
            {
                Seed = 42
            });

            Assert.Equal(42, simulation.Options.Seed);
        }

        /// <summary>Verifies that the simulation project has no project references.</summary>
        [Fact]
        public void ProjectHasNoProjectReferences()
        {
            string projectPath = FindClanIronSimProject();
            XDocument document = XDocument.Load(projectPath);

            Assert.DoesNotContain(
                document.Descendants("ProjectReference"),
                reference => reference.Attribute("Include") is not null);
        }

        private static string FindClanIronSimProject()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                string projectPath = Path.Combine(directory.FullName, "ClanIronSim", "ClanIronSim.csproj");
                if (File.Exists(projectPath))
                {
                    return projectPath;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException("Could not locate ClanIronSim.csproj.");
        }
    }
}
