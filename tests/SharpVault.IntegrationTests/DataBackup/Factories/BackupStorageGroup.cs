// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.IntegrationTests.DataBackup.Support;

namespace SharpVault.IntegrationTests.DataBackup.Factories;

[CollectionDefinition(nameof(BackupStorageGroup))]
public sealed class BackupStorageGroup : ICollectionFixture<BackupStorageFixture>;
