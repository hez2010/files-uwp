// Copyright (c) Files Community
// Licensed under the MIT License.

using Microsoft.Extensions.Logging;
using System.Globalization;
using System.IO;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;
using WinRT;

namespace Files.App.Utils.Storage
{
	internal readonly record struct FileDragItem(string Path, bool IsFolder)
	{
		internal string? FileSystemPath { get; init; }
	}

	internal static class FileDragData
	{
		// Files targets use the original provider paths even when a desktop target needs temporary copies.
		internal const string SourceItemsFormat = "Files.VirtualDragItems";

		internal static void Set(DataPackage target, IReadOnlyList<ListedItem> items, StorageFolderWithPath? root, StorageFolderWithPath? parent)
		{
			var package = new DataPackage();
			var parsingNames = items.Select(item =>
			{
				var path = item.GetRequiredPath();
				if (item.IsAlternateStream || FtpHelpers.IsFtpPath(path) || ZipStorageFolder.IsZipPath(path, includeRoot: false))
					return null;
				return item.IsRecycleBinItem ? ShellPath.GetRecycleBinParsingName(path) : path;
			}).ToArray();

			if (GetFileSystemIdList(parsingNames, out var fileSystemPaths) is { } idList)
			{
				package.SetData(ShellDataObject.ShellIdListArrayFormat, new MemoryStream(idList, writable: false).AsRandomAccessStream());
			}
			else if (fileSystemPaths.All(path => path is not null))
			{
				package.SetStorageItems(items.Select((item, index) => VirtualStorageItem.FromListedItem(item, fileSystemPaths[index]!)), false);
			}
			else
			{
				var sources = items.Select((item, index) => new FileDragItem(item.GetRequiredPath(), item.IsFolder && !item.IsArchive)
				{
					FileSystemPath = fileSystemPaths[index],
				}).ToArray();

				byte[] originals = JsonSerializer.SerializeToUtf8Bytes(sources, AppJsonSerializerContext.Default.FileDragItemArray);
				package.SetData(SourceItemsFormat, new MemoryStream(originals, writable: false).AsRandomAccessStream());
				package.RequestedOperation = DataPackageOperation.Copy;
				var preparedIdList = new Lazy<Task<byte[]>>(() => PrepareFileListAsync(sources, root, parent));
				SetStorageItemsProvider(package, async () => new MemoryStream(await preparedIdList.Value, writable: false).AsRandomAccessStream());
			}
			FileDropDataObject.Attach(target, package);
		}

		internal static void SetFile(DataPackage target, string path)
		{
			var package = new DataPackage { RequestedOperation = target.RequestedOperation };
			SetStorageItemsProvider(package, async () => new IStorageItem[] { await StorageFile.GetFileFromPathAsync(path) });
			FileDropDataObject.Attach(target, package);
		}

		private static byte[]? GetFileSystemIdList(IReadOnlyList<string?> parsingNames, out string?[] fileSystemPaths)
		{
			fileSystemPaths = new string?[parsingNames.Count];
			var shellItems = new List<ShellItem>(parsingNames.Count);
			try
			{
				for (int i = 0; i < parsingNames.Count; i++)
				{
					if (parsingNames[i] is not string path)
						continue;
					var shellItem = SafetyExtensions.IgnoreExceptions(() => new ShellItem(path));
					if (shellItem is not null)
					{
						shellItems.Add(shellItem);
						fileSystemPaths[i] = shellItem.FileSystemPath;
					}
					if (fileSystemPaths[i] is null && SystemIO.Path.Exists(path))
						fileSystemPaths[i] = path;
				}

				return shellItems.Count == parsingNames.Count && fileSystemPaths.All(path => path is not null)
					? ShellDataObject.GetShellIdListArray(ShellDataObject.Create(shellItems))
					: null;
			}
			finally
			{
				foreach (var item in shellItems)
					item.Dispose();
			}
		}

		private static void SetStorageItemsProvider(DataPackage package, Func<Task<object>> getData)
		{
			package.SetDataProvider(StandardDataFormats.StorageItems, async request =>
			{
				try
				{
					var deferral = request.GetDeferral();
					try
					{
						request.SetData(await getData());
					}
					finally
					{
						deferral.Complete();
					}
				}
				catch (OperationCanceledException)
				{
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Could not provide dragged storage items.");
				}
			});
		}

		private static async Task<byte[]> PrepareFileListAsync(FileDragItem[] sources, StorageFolderWithPath? root, StorageFolderWithPath? parent)
		{
			// A recipient can open a path after the drag completes. Windows manages the lifetime of the app's temporary folder.
			var staging = await ApplicationData.Current.TemporaryFolder.CreateFolderAsync(Guid.NewGuid().ToString("N"));
			try
			{
				// Enumerated archive items retain their backing file, credentials and encoding, including implicit directories.
				var children = parent?.Item is ZipStorageFolder or FtpStorageFolder
					? (await parent.Item.GetItemsAsync())?.ToLookup(item => item.Path, StringComparer.Ordinal)
					: null;
				var paths = new string[sources.Length];
				for (int i = 0; i < sources.Length; i++)
				{
					var source = sources[i];
					if (source.FileSystemPath is { } localPath)
					{
						paths[i] = localPath;
						continue;
					}

					// Separate parents preserve identical names from different source directories.
					var destination = await staging.CreateFolderAsync(i.ToString(CultureInfo.InvariantCulture));
					var item = children?[source.Path].FirstOrDefault() ?? await ResolveItemAsync(source, root, parent);
					if (item is IPasswordProtectedItem protectedItem)
						protectedItem.PasswordRequestedCallback = UIFilesystemHelpers.RequestPassword;

					if (source.IsFolder)
					{
						var folder = item.AsBaseStorageFolder()!;
						var copy = await FilesystemOperations.CloneDirectoryAsync(folder, new SystemStorageFolder(destination), folder.Name);
						paths[i] = copy.Path;
					}
					else
					{
						var file = item.AsBaseStorageFile()!;
						var copy = await file.CopyAsync(destination, file.Name, NameCollisionOption.FailIfExists)
							?? throw new IOException($"Could not copy '{source.Path}' for drag and drop.");
						paths[i] = copy.Path;
					}
				}
				return GetFileSystemIdList(paths, out _) ?? throw new IOException("Could not render the dragged file list.");
			}
			catch
			{
				await staging.DeleteAsync(StorageDeleteOption.PermanentDelete);
				throw;
			}
		}

		private static async Task<IStorageItem> ResolveItemAsync(FileDragItem item, StorageFolderWithPath? root, StorageFolderWithPath? parent)
		{
			IStorageItem? source = item.IsFolder
				? await StorageFileExtensions.DangerousGetFolderFromPathAsync(item.Path, root, parent)
				: await StorageFileExtensions.DangerousGetFileFromPathAsync(item.Path, root, parent);

			return source ?? throw new FileNotFoundException(null, item.Path);
		}

		[DynamicWindowsRuntimeCast(typeof(IRandomAccessStream))]
		internal static async Task<IStorageItemWithPath[]?> ReadSourceItemsAsync(DataPackageView view)
		{
			try
			{
				if (await view.GetDataAsync(SourceItemsFormat) is IRandomAccessStream stream)
				{
					using var input = stream.GetInputStreamAt(0).AsStreamForRead();
					var items = await JsonSerializer.DeserializeAsync(input, AppJsonSerializerContext.Default.FileDragItemArray);
					if (items is { Length: > 0 } && items.All(item => !string.IsNullOrEmpty(item.Path)))
						return items.DistinctBy(item => item.Path).Select(item => StorageHelpers.FromPathAndType(item.Path, item.IsFolder ? FilesystemItemType.Directory : FilesystemItemType.File)).ToArray();
				}
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not read the original dragged items.");
			}
			return null;
		}
	}
}
