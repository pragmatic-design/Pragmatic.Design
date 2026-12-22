using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Configuration.Kubernetes.Tests;

/// <summary>
///     The two ways to turn this package on.
/// </summary>
/// <remarks>
///     Asserted on the registration rather than on a resolved store: building the client reads a
///     kubeconfig or the in-cluster service account, neither of which a unit test has. What has to
///     hold is that asking for the ConfigMap store leaves an <c>IConfigurationStore</c>, and asking
///     for the Secret store leaves an <c>ISecretStore</c> — the two are separate calls, and getting
///     one when you meant the other is the mistake worth catching.
/// </remarks>
public class KubernetesConfigurationExtensionsTests
{
    [Fact]
    public void AddKubernetesConfigurationStore_RegistersTheConfigurationStore()
    {
        var services = new ServiceCollection();

        services.AddKubernetesConfigurationStore(o => o.Namespace = "default");

        services.Should().Contain(d => d.ServiceType == typeof(IConfigurationStore));
    }

    [Fact]
    public void AddKubernetesSecretStore_RegistersTheSecretStore()
    {
        var services = new ServiceCollection();

        services.AddKubernetesSecretStore(o => o.Namespace = "default");

        services.Should().Contain(d => d.ServiceType == typeof(ISecretStore));
    }

    /// <remarks>
    ///     The kubeconfig is YAML, read by the YamlDotNet that KubernetesClient depends on. The repository
    ///     pins a newer YamlDotNet than the one KubernetesClient was built against (a security fix), so this
    ///     is the call that would fail if the two stopped agreeing at run time.
    /// </remarks>
    [Fact]
    public void A_kubeconfig_file_is_read_into_the_client()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kubeconfig-{Guid.NewGuid():N}.yaml");
        File.WriteAllText(path, """
            apiVersion: v1
            kind: Config
            clusters:
            - name: test
              cluster:
                server: https://127.0.0.1:6443
            users:
            - name: test
              user:
                token: not-a-real-token
            contexts:
            - name: test
              context:
                cluster: test
                user: test
                namespace: pragmatic
            current-context: test
            """);
        try
        {
            var services = new ServiceCollection();
            services.AddKubernetesConfigurationStore(o => o.KubeConfigPath = path);
            using var provider = services.BuildServiceProvider();

            var client = provider.GetRequiredService<k8s.IKubernetes>();

            client.BaseUri.Should().Be(new Uri("https://127.0.0.1:6443"));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
