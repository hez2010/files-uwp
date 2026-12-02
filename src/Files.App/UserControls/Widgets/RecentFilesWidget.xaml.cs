// Copyright (c) Files Community
// Licensed under the MIT License.

using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;

namespace Files.App.UserControls.Widgets
{
	/// <summary>
	/// Represents a control that displays a list of recent files with <see cref="WidgetFolderCardItem"/>.
	/// </summary>
	public sealed partial class RecentFilesWidget : UserControl
	{
		public RecentFilesWidgetViewModel ViewModel { get; set; } = Ioc.Default.GetRequiredService<RecentFilesWidgetViewModel>();

		public RecentFilesWidget()
		{
			InitializeComponent();
		}

		private void RecentFilesListView_ItemClick(object sender, ItemClickEventArgs e)
		{
			if (e.ClickedItem is not RecentItem { Path: { Length: > 0 } path })
				return;

			ViewModel.NavigateToPath(path);
		}

		private void RecentFilesListView_RightTapped(object sender, RightTappedRoutedEventArgs e)
		{
			ViewModel.BuildItemContextMenu(e.OriginalSource, e);
		}

		private void RecentFilesListView_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
		{
			if (e.Items.FirstOrDefault() is not RecentItem { Path: { Length: > 0 } path })
			{
				e.Cancel = true;
				return;
			}

			try
			{
				e.Data.RequestedOperation = DataPackageOperation.Move | DataPackageOperation.Copy | DataPackageOperation.Link;
				FileDragData.SetFile(e.Data, path);
			}
			catch (Exception)
			{
				e.Cancel = true;
			}
		}
	}
}
