// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Reflection;
using System.Runtime.CompilerServices;

namespace SharpVault.UnitTests.Architecture;

public sealed class DtoContractTests
{
    private const string DtosAssemblyName = "SharpVault.Dtos";
    private const string ContinuationTokenName = "ContinuationToken";
    private const string SecretIdName = "SecretId";
    private const string StrictEnumConverterName = "SharpVault.Dtos.Serialization.StrictEnumJsonConverter`1";

    private static readonly string[] CredentialWords = ["Secret", "Password", "Key", "Credential", "Etag"];

    [Fact]
    [Trait("Category", "Security")]
    public void DtoPropertyNames_Always_ContainNoCredentialWords()
    {
        var bags = PropertyBags();

        var offenders = bags
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.Name is not (ContinuationTokenName or SecretIdName))
                .Where(property => CredentialWords.Any(word => property.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .Select(property => type.FullName + "." + property.Name))
            .ToList();

        Assert.NotEmpty(bags);
        Assert.Empty(offenders);
    }

    private static Assembly LoadDtos() => Assembly.Load(new AssemblyName(DtosAssemblyName));

    private static List<Type> PublicTypes() =>
        LoadDtos().GetTypes()
            .Where(type => type.IsPublic || type.IsNestedPublic)
            .Where(type => type.GetCustomAttribute<CompilerGeneratedAttribute>() is null)
            .ToList();

    private static List<Type> PropertyBags() =>
        PublicTypes().Where(type => IsSealedPropertyBag(type) && !IsStrictEnumConverter(type)).ToList();

    private static bool IsStrictEnumConverter(Type type) => type.FullName == StrictEnumConverterName;

    private static bool IsSealedPropertyBag(Type type) => type.IsClass && type.IsSealed && !type.IsAbstract;
}
