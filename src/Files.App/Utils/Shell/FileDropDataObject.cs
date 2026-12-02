// Copyright (c) Files Community
// Licensed under the MIT License.

using System.Runtime.InteropServices.Marshalling;
using Windows.ApplicationModel.DataTransfer;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;
using WinRT;

namespace Files.App.Utils.Shell
{
	[GeneratedComClass]
	internal sealed unsafe partial class FileDropDataObject(IDataObject source) : IDataObject, IDataObjectAsyncCapability, IAgileObject
	{
		private readonly IDataObjectAsyncCapability asyncCapability = (IDataObjectAsyncCapability)source;

		internal static void Attach(DataPackage target, DataPackage sourcePackage)
		{
			sourcePackage.As<IDataObjectProvider>().GetDataObject(out var dataObject).ThrowOnFailure();
			target.As<IDataObjectProvider>().SetDataObject(new FileDropDataObject(dataObject)).ThrowOnFailure();
		}

		// WinRT requires a single medium for CF_HDROP. OLE receivers can offer a mask of acceptable media.
		private static HRESULT SelectMedium(FORMATETC* request, out FORMATETC selected)
		{
			selected = default;
			if (request is null)
				return HRESULT.E_POINTER;

			selected = *request;
			if (selected.cfFormat == ShellDataObject.CfHDrop)
			{
				selected.tymed &= (uint)TYMED.TYMED_HGLOBAL;
				if (selected.tymed == 0)
					return HRESULT.DV_E_TYMED;
			}

			return HRESULT.S_OK;
		}

		public HRESULT GetData(FORMATETC* request, out STGMEDIUM medium)
		{
			var result = SelectMedium(request, out var selected);
			if (result.Succeeded)
				return source.GetData(&selected, out medium);

			medium = default;
			return result;
		}

		public HRESULT QueryGetData(FORMATETC* request)
		{
			var result = SelectMedium(request, out var selected);
			return result.Succeeded ? source.QueryGetData(&selected) : result;
		}

		public HRESULT GetDataHere(FORMATETC* format, ref STGMEDIUM medium) => source.GetDataHere(format, ref medium);
		public HRESULT GetCanonicalFormatEtc(FORMATETC* input, FORMATETC* output) => source.GetCanonicalFormatEtc(input, output);
		public HRESULT SetData(FORMATETC* format, in STGMEDIUM medium, BOOL release) => source.SetData(format, in medium, release);
		public HRESULT EnumFormatEtc(uint direction, out IEnumFORMATETC formats) => source.EnumFormatEtc(direction, out formats);
		public HRESULT DAdvise(FORMATETC* format, uint flags, IAdviseSink sink, out uint connection) => source.DAdvise(format, flags, sink, out connection);
		public HRESULT DUnadvise(uint connection) => source.DUnadvise(connection);
		public HRESULT EnumDAdvise(out IEnumSTATDATA advise) => source.EnumDAdvise(out advise);

		public HRESULT SetAsyncMode(BOOL asyncMode) => asyncCapability.SetAsyncMode(asyncMode);
		public HRESULT GetAsyncMode(BOOL* asyncMode) => asyncCapability.GetAsyncMode(asyncMode);
		public HRESULT StartOperation(IBindCtx context) => asyncCapability.StartOperation(context);
		public HRESULT InOperation(BOOL* inOperation) => asyncCapability.InOperation(inOperation);
		public HRESULT EndOperation(HRESULT result, IBindCtx context, uint effects) => asyncCapability.EndOperation(result, context, effects);
	}
}
