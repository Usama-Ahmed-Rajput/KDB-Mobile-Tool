using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Classifies Windows USB PnP devices to distinguish verified mobile servicing interfaces
/// from general laptop hardware, peripherals, and unrelated USB endpoints.
/// </summary>
public interface IMobileDeviceClassifier
{
    DeviceClassificationResult Classify(UsbDeviceInfo device);
}
