// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.IntegrationTests.Factories;

[CollectionDefinition(nameof(KeyVaultRewrapTestGroup))]
public sealed class KeyVaultRewrapTestGroup : ICollectionFixture<KeyVaultRewrapTestFactory>;
