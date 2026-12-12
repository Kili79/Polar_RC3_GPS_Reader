using HidSharp;
using Microsoft.Win32.SafeHandles;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;

//RC3 reader v.0.0.1
//Connection & .bin read & dianostics ok
//.xml ok
//Route on map is not accurate & pic creation
//Code has lots of unneeded scrap (reverse engineering thing)
//Comment language is mixed eng & fin


namespace Polar_RC3_reader
{
    public partial class Form1 : Form
    {


        private CancellationTokenSource _inputReportCts;
        private Task _inputReportTask;

        private bool _isListening = false;

        private const int POLAR_VENDOR_ID = 0x0DA4;
        private const int POLAR_PRODUCT_ID = 0x0006;
        private const byte POLAR_INPUT_REPORT_ID = 0x11;

        // Windows HID API

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll",
    SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);


        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;

        private static readonly IntPtr INVALID_HANDLE_VALUE =
            new IntPtr(-1);

        private const int HIDP_STATUS_SUCCESS = 0x00110000;

        private enum HIDP_REPORT_TYPE
        {
            HidP_Input = 0,
            HidP_Output = 1,
            HidP_Feature = 2
        }


        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;

            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;

            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;

            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;

            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")]
        private static extern bool HidD_GetPreparsedData(
            IntPtr HidDeviceObject,
            out IntPtr PreparsedData);

        [DllImport("hid.dll")]
        private static extern bool HidD_FreePreparsedData(
            IntPtr PreparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetCaps(
            IntPtr PreparsedData,
            out HIDP_CAPS Capabilities);

        [DllImport("hid.dll")]
        private static extern int HidP_GetValueCaps(
    int ReportType,
    IntPtr ValueCaps,
    ref ushort ValueCapsLength,
    IntPtr PreparsedData);

        [DllImport("hid.dll")]
        private static extern int HidP_GetButtonCaps(
    HIDP_REPORT_TYPE ReportType,
    IntPtr ButtonCaps,
    ref ushort ButtonCapsLength,
    IntPtr PreparsedData);


        [StructLayout(LayoutKind.Explicit, Size = 16)]
        private struct HIDP_VALUE_CAPS_UNION
        {
            [FieldOffset(0)]
            public ushort UsageMin;

            [FieldOffset(2)]
            public ushort UsageMax;

            [FieldOffset(4)]
            public ushort StringMin;

            [FieldOffset(6)]
            public ushort StringMax;

            [FieldOffset(8)]
            public ushort DesignatorMin;

            [FieldOffset(10)]
            public ushort DesignatorMax;

            [FieldOffset(12)]
            public ushort DataIndexMin;

            [FieldOffset(14)]
            public ushort DataIndexMax;

            [FieldOffset(0)]
            public ushort Usage;

            [FieldOffset(4)]
            public ushort StringIndex;

            [FieldOffset(8)]
            public ushort DesignatorIndex;

            [FieldOffset(12)]
            public ushort DataIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_VALUE_CAPS
        {
            public ushort UsagePage;
            public byte ReportID;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsAlias;

            public ushort BitField;
            public ushort LinkCollection;
            public ushort LinkUsage;
            public ushort LinkUsagePage;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsRange;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsStringRange;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsDesignatorRange;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsAbsolute;

            [MarshalAs(UnmanagedType.U1)]
            public bool HasNull;

            public byte Reserved;

            public ushort BitSize;
            public ushort ReportCount;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 5)]
            public ushort[] Reserved2;

            // Correct order according to Windows HID API
            public uint UnitsExp;
            public uint Units;

            public int LogicalMin;
            public int LogicalMax;

            public int PhysicalMin;
            public int PhysicalMax;

            // UNION must be the last member
            public HIDP_VALUE_CAPS_UNION Data;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_BUTTON_CAPS
        {
            public ushort UsagePage;
            public byte ReportID;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsAlias;

            public ushort BitField;
            public ushort LinkCollection;
            public ushort LinkUsage;
            public ushort LinkUsagePage;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsRange;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsStringRange;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsDesignatorRange;

            [MarshalAs(UnmanagedType.U1)]
            public bool IsAbsolute;

            public uint Reserved1;
            public uint Reserved2;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 10)]
            public uint[] Reserved3;

            public HIDP_VALUE_CAPS_UNION Data;
        }

        private struct ExerciseSample
        {
            public int Second;
            public int HeartRate;
            public double SpeedKmh;
            public int Altitude;
            public double? Latitude;
            public double? Longitude;
        } // end struct ExerciseSample

        public Form1()
        {
            InitializeComponent();


            Ireport_Btn.Click += Ireport_Btn_Click;

            Ireport_Btn.Text = "START LISTENING";
            Ireport_Btn.BackColor = Color.ForestGreen;
            Ireport_Btn.ForeColor = Color.White;
        }

        private void LogToForm(string message)
        {
            if (IsDisposed || !IsHandleCreated)
                return;

            if (Log_RTB.InvokeRequired)
            {
                try
                {
                    Log_RTB.BeginInvoke(
                        new Action(() =>
                        {
                            if (!Log_RTB.IsDisposed)
                            {
                                Log_RTB.AppendText(
                                    message + "\r\n");

                                Log_RTB.SelectionStart =
                                    Log_RTB.TextLength;

                                Log_RTB.ScrollToCaret();
                            }
                        }));
                }
                catch (InvalidOperationException)
                {
                    // Form is closing
                }
            }
            else
            {
                Log_RTB.AppendText(message + "\r\n");

                Log_RTB.SelectionStart = Log_RTB.TextLength;
                Log_RTB.ScrollToCaret();
            }
        }

        private void FindPolarDevice()
        {
            Log_RTB.AppendText("Polar RC3 GPS USB Explorer\r\n");
            Log_RTB.AppendText("--------------------------\r\n");

            try
            {
                using (ManagementObjectSearcher searcher =
                    new ManagementObjectSearcher(
                        "SELECT * FROM Win32_PnPEntity"))
                {
                    foreach (ManagementObject device in searcher.Get())
                    {
                        string name = device["Name"] != null
                            ? device["Name"].ToString()
                            : "";

                        string id = device["DeviceID"] != null
                            ? device["DeviceID"].ToString()
                            : "";

                        if (name.IndexOf("Polar",
                                StringComparison.OrdinalIgnoreCase) >= 0 ||
                            id.IndexOf("VID_0DA4",
                                StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Log_RTB.AppendText("\r\n");
                            Log_RTB.AppendText("DEVICE FOUND!\r\n");
                            Log_RTB.AppendText("Name: " + name + "\r\n");
                            Log_RTB.AppendText("Device ID: " + id + "\r\n");
                            Log_RTB.AppendText("\r\n");
                        }
                    }
                }

                Log_RTB.AppendText("\r\nScan completed.\r\n");
                Log_RTB.AppendText("\r\n");
            }
            catch (Exception ex)
            {
                Log_RTB.AppendText("ERROR: " + ex.Message + "\r\n");
                Log_RTB.AppendText("\r\n");
            }

            // Scroll to the latest log entry
            Log_RTB.SelectionStart = Log_RTB.TextLength;
            Log_RTB.ScrollToCaret();
        }

        private void FindPolarHidDetails()
        {
            Log_RTB.AppendText(
                "\r\n--- POLAR HID DETAILS ---\r\n");

            try
            {
                using (ManagementObjectSearcher searcher =
                    new ManagementObjectSearcher(
                        "SELECT * FROM Win32_PnPEntity"))
                {
                    foreach (ManagementObject device in searcher.Get())
                    {
                        string id = device["DeviceID"] != null
                            ? device["DeviceID"].ToString()
                            : "";

                        if (id.IndexOf("VID_0DA4",
                            StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Log_RTB.AppendText(
                                "\r\nDevice: " +
                                device["Name"] + "\r\n");

                            Log_RTB.AppendText(
                                "Manufacturer: " +
                                device["Manufacturer"] + "\r\n");

                            Log_RTB.AppendText(
                                "PNP Class: " +
                                device["PNPClass"] + "\r\n");

                            Log_RTB.AppendText(
                                "Status: " +
                                device["Status"] + "\r\n");

                            Log_RTB.AppendText(
                                "Device ID: " + id + "\r\n");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log_RTB.AppendText(
                    "ERROR: " + ex.Message + "\r\n");
            }

            Log_RTB.SelectionStart = Log_RTB.TextLength;
            Log_RTB.ScrollToCaret();
        }


        private void ReadPolarHidInfo()
        {
            Log_RTB.AppendText(
                "\r\n--- POLAR HID DEVICE INFORMATION ---\r\n");

            try
            {
                var devices = DeviceList.Local.GetHidDevices();

                foreach (HidDevice device in devices)
                {
                    if (device.VendorID == 0x0DA4 &&
                        device.ProductID == 0x0006)
                    {
                        Log_RTB.AppendText("\r\nPOLAR DEVICE FOUND!\r\n");

                        Log_RTB.AppendText(
                            "Vendor ID: " +
                            device.VendorID.ToString("X4") + "\r\n");

                        Log_RTB.AppendText(
                            "Product ID: " +
                            device.ProductID.ToString("X4") + "\r\n");

                        Log_RTB.AppendText(
                            "Manufacturer: " +
                            device.GetManufacturer() + "\r\n");

                        Log_RTB.AppendText(
                            "Product: " +
                            device.GetProductName() + "\r\n");

                        Log_RTB.AppendText(
                            "Serial Number: " +
                            device.GetSerialNumber() + "\r\n");

                        Log_RTB.AppendText(
                            "Max Input Report Length: " +
                            device.GetMaxInputReportLength() + "\r\n");

                        Log_RTB.AppendText(
                            "Max Output Report Length: " +
                            device.GetMaxOutputReportLength() + "\r\n");

                        Log_RTB.AppendText(
                            "Max Feature Report Length: " +
                            device.GetMaxFeatureReportLength() + "\r\n");
                    }
                }
            }
            catch (Exception ex)
            {
                Log_RTB.AppendText(
                    "ERROR: " + ex.Message + "\r\n");
            }

            Log_RTB.SelectionStart = Log_RTB.TextLength;
            Log_RTB.ScrollToCaret();
        }


        private void Find_Btn_Click(object sender, EventArgs e)
        {
            FindPolarDevice();
            FindPolarHidDetails();
            ReadPolarHidInfo();
        }


        private void ReadPolarHidCapabilities()
        {
            Log_RTB.AppendText(
           "\r\n====================================\r\n");

            Log_RTB.AppendText(
                "POLAR HID CAPABILITIES\r\n");

            Log_RTB.AppendText(
                "====================================\r\n");

            try
            {
                var devices = DeviceList.Local.GetHidDevices();

                bool found = false;

                foreach (HidDevice device in devices)
                {
                    if (device.VendorID != 0x0DA4 ||
                        device.ProductID != 0x0006)
                    {
                        continue;
                    }

                    found = true;

                    Log_RTB.AppendText("\r\nPOLAR DEVICE FOUND!\r\n");

                    int capsSize = Marshal.SizeOf(
                    typeof(HIDP_VALUE_CAPS));

                    Log_RTB.AppendText(
                        "HIDP_VALUE_CAPS structure size: " +
                        capsSize + " bytes\r\n");

                    Log_RTB.AppendText(
                        "Device: " + device.GetProductName() + "\r\n");

                    Log_RTB.AppendText(
                        "Manufacturer: " + device.GetManufacturer() + "\r\n");

                    Log_RTB.AppendText(
                        "Vendor ID: " + device.VendorID.ToString("X4") + "\r\n");

                    Log_RTB.AppendText(
                        "Product ID: " + device.ProductID.ToString("X4") + "\r\n");

                    Log_RTB.AppendText(
                        "Device Path: " + device.DevicePath + "\r\n");

                    Log_RTB.AppendText("\r\n--- HID REPORT LENGTHS ---\r\n");

                    Log_RTB.AppendText(
                        "Input: " + device.GetMaxInputReportLength() + "\r\n");

                    Log_RTB.AppendText(
                        "Output: " + device.GetMaxOutputReportLength() + "\r\n");

                    Log_RTB.AppendText(
                        "Feature: " + device.GetMaxFeatureReportLength() + "\r\n");

                    IntPtr preparsedData = IntPtr.Zero;

                    try
                    {
                        using (SafeFileHandle hidHandle = CreateFile(
                            device.DevicePath,
                            0,
                            0x00000003,
                            IntPtr.Zero,
                            3,
                            0,
                            IntPtr.Zero))
                        {
                            if (hidHandle.IsInvalid)
                            {
                                Log_RTB.AppendText(
                                    "ERROR: Cannot open HID device. Windows error: " +
                                    Marshal.GetLastWin32Error() + "\r\n");

                                continue;
                            }

                            Log_RTB.AppendText(
                                "\r\nHID device opened successfully.\r\n");

                            IntPtr handle = hidHandle.DangerousGetHandle();

                            Log_RTB.AppendText(
                                "\r\n--- HID API CAPABILITIES ---\r\n");

                            if (!HidD_GetPreparsedData(
                                handle, out preparsedData))
                            {
                                Log_RTB.AppendText(
                                    "ERROR: Cannot read HID preparsed data.\r\n");

                                continue;
                            }

                            HIDP_CAPS caps;

                            int result = HidP_GetCaps(
                                preparsedData, out caps);

                            if (result != 0x00110000)
                            {
                                Log_RTB.AppendText(
                                    "ERROR: HidP_GetCaps failed. Status: " +
                                    result.ToString("X8") + "\r\n");

                                continue;
                            }

                            Log_RTB.AppendText(
                                "Usage Page: 0x" +
                                caps.UsagePage.ToString("X4") + "\r\n");

                            Log_RTB.AppendText(
                                "Usage: 0x" +
                                caps.Usage.ToString("X4") + "\r\n");

                            Log_RTB.AppendText(
                                "Input Report Length: " +
                                caps.InputReportByteLength + "\r\n");

                            Log_RTB.AppendText(
                                "Output Report Length: " +
                                caps.OutputReportByteLength + "\r\n");

                            Log_RTB.AppendText(
                                "Feature Report Length: " +
                                caps.FeatureReportByteLength + "\r\n");

                            Log_RTB.AppendText(
                                "\r\n--- REPORT COUNTS ---\r\n");

                            Log_RTB.AppendText(
                                "Input Button Caps: " +
                                caps.NumberInputButtonCaps + "\r\n");

                            Log_RTB.AppendText(
                                "Input Value Caps: " +
                                caps.NumberInputValueCaps + "\r\n");

                            Log_RTB.AppendText(
                                "Input Data Indices: " +
                                caps.NumberInputDataIndices + "\r\n");

                            Log_RTB.AppendText(
                                "Output Button Caps: " +
                                caps.NumberOutputButtonCaps + "\r\n");

                            Log_RTB.AppendText(
                                "Output Value Caps: " +
                                caps.NumberOutputValueCaps + "\r\n");

                            Log_RTB.AppendText(
                                "Feature Button Caps: " +
                                caps.NumberFeatureButtonCaps + "\r\n");

                            Log_RTB.AppendText(
                                "Feature Value Caps: " +
                                caps.NumberFeatureValueCaps + "\r\n");

                            Log_RTB.AppendText(
                                "\r\nHID capabilities read successfully.\r\n");


                            Log_RTB.AppendText(
    "\r\n--- STRUCTURE FIELD OFFSETS ---\r\n");

                            string[] fields =
                            {
    "UsagePage",
    "ReportID",
    "BitSize",
    "ReportCount",
    "Data",
    "UnitsExp",
    "Units",
    "LogicalMin",
    "LogicalMax",
    "PhysicalMin",
    "PhysicalMax"
};

                            foreach (string field in fields)
                            {
                                int offset = (int)Marshal.OffsetOf(
                                    typeof(HIDP_VALUE_CAPS), field);

                                Log_RTB.AppendText(
                                    field + ": " + offset + "\r\n");
                            }


                            // Read Input Value Capabilities
                            ReadHidValueCaps(
                                preparsedData,
                                caps.NumberInputValueCaps,
                                0,
                                "INPUT");

                            // Read Output Value Capabilities
                            ReadHidValueCaps(
                                preparsedData,
                                caps.NumberOutputValueCaps,
                                1,
                                "OUTPUT");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log_RTB.AppendText(
                            "HID ERROR: " + ex.Message + "\r\n");
                    }
                    finally
                    {
                        if (preparsedData != IntPtr.Zero)
                        {
                            HidD_FreePreparsedData(preparsedData);
                        }
                    }
                }

                if (!found)
                {
                    Log_RTB.AppendText(
                        "\r\nPolar RC3 GPS not found.\r\n");
                }
            }
            catch (Exception ex)
            {
                Log_RTB.AppendText(
                    "\r\nERROR: " + ex.Message + "\r\n");
            }

            Log_RTB.AppendText(
                "\r\nHID inspection completed.\r\n");

            Log_RTB.SelectionStart = Log_RTB.TextLength;
            Log_RTB.ScrollToCaret();
        }

        private void HIDC_BTN_Click(object sender, EventArgs e)
        {
            ReadPolarHidCapabilities();
        }

        private void ReadHidValueCaps(
    IntPtr preparsedData,
    ushort valueCount,
    int reportType,
    string reportName)
        {
            Log_RTB.AppendText(
                "\r\n--- " + reportName + " VALUE CAPS ---\r\n");

            if (valueCount == 0)
            {
                Log_RTB.AppendText(
                    "No value capabilities found.\r\n");
                return;
            }

            int structSize = Marshal.SizeOf(
                typeof(HIDP_VALUE_CAPS));

            IntPtr buffer = IntPtr.Zero;

            try
            {
                buffer = Marshal.AllocHGlobal(
                    structSize * valueCount);

                ushort count = valueCount;

                int result = HidP_GetValueCaps(
                    reportType,
                    buffer,
                    ref count,
                    preparsedData);

                if (result != 0x00110000)
                {
                    Log_RTB.AppendText(
                        "HidP_GetValueCaps failed: 0x" +
                        result.ToString("X8") + "\r\n");
                    return;
                }

                Log_RTB.AppendText(
                    "Number of value caps: " + count + "\r\n");


                int size = Marshal.SizeOf(typeof(HIDP_VALUE_CAPS));

                Log_RTB.AppendText(
                    "HIDP_VALUE_CAPS size: " + size + "\r\n");


                Log_RTB.AppendText(
    "\r\n--- STRUCTURE FIELD OFFSETS ---\r\n");

                string[] fields =
                {
    "UsagePage",
    "ReportID",
    "BitSize",
    "ReportCount",
    "UnitsExp",
    "Units",
    "LogicalMin",
    "LogicalMax",
    "PhysicalMin",
    "PhysicalMax",
    "Data"
};

                foreach (string field in fields)
                {
                    int offset = (int)Marshal.OffsetOf(
                        typeof(HIDP_VALUE_CAPS), field);

                    Log_RTB.AppendText(
                        field + ": " + offset + "\r\n");
                }

                for (int i = 0; i < count; i++)
                {
                    IntPtr itemPtr = IntPtr.Add(
                        buffer, i * structSize);

                    HIDP_VALUE_CAPS value =
                        (HIDP_VALUE_CAPS)Marshal.PtrToStructure(
                            itemPtr,
                            typeof(HIDP_VALUE_CAPS));

                    // Dump raw HIDP_VALUE_CAPS memory
                    byte[] rawData = new byte[structSize];

                    Marshal.Copy(
                        itemPtr,
                        rawData,
                        0,
                        structSize);

                    Log_RTB.AppendText(
                        "\r\nRAW HID VALUE CAPS DATA:\r\n");

                    for (int j = 0; j < rawData.Length; j += 16)
                    {
                        StringBuilder hex = new StringBuilder();

                        for (int k = j;
                             k < Math.Min(j + 16, rawData.Length);
                             k++)
                        {
                            hex.Append(rawData[k].ToString("X2"));
                            hex.Append(" ");
                        }

                        Log_RTB.AppendText(
                            j.ToString("X2") + ": " + hex + "\r\n");
                    }


                    Log_RTB.AppendText(
                        "\r\nValue Capability #" + (i + 1) + "\r\n");

                    Log_RTB.AppendText(
                        "Usage Page: 0x" +
                        value.UsagePage.ToString("X4") + "\r\n");

                    Log_RTB.AppendText(
                        "Report ID: " + value.ReportID + "\r\n");

                    Log_RTB.AppendText(
                        "Bit Size: " + value.BitSize + "\r\n");

                    Log_RTB.AppendText(
                        "Report Count: " + value.ReportCount + "\r\n");

                    Log_RTB.AppendText(
                        "Link Collection: " +
                        value.LinkCollection + "\r\n");

                    Log_RTB.AppendText(
                        "Link Usage: 0x" +
                        value.LinkUsage.ToString("X4") + "\r\n");

                    Log_RTB.AppendText(
                        "Link Usage Page: 0x" +
                        value.LinkUsagePage.ToString("X4") + "\r\n");

                    Log_RTB.AppendText(
                        "Is Range: " + value.IsRange + "\r\n");

                    Log_RTB.AppendText(
                        "Is Absolute: " + value.IsAbsolute + "\r\n");

                    Log_RTB.AppendText(
                        "Has Null: " + value.HasNull + "\r\n");

                    Log_RTB.AppendText(
                        "Logical Minimum: " +
                        value.LogicalMin + "\r\n");

                    Log_RTB.AppendText(
                        "Logical Maximum: " +
                        value.LogicalMax + "\r\n");

                    Log_RTB.AppendText(
                        "Physical Minimum: " +
                        value.PhysicalMin + "\r\n");

                    Log_RTB.AppendText(
                        "Physical Maximum: " +
                        value.PhysicalMax + "\r\n");

                    if (value.IsRange)
                    {
                        Log_RTB.AppendText(
                            "Usage Minimum: 0x" +
                            value.Data.UsageMin.ToString("X4") + "\r\n");

                        Log_RTB.AppendText(
                            "Usage Maximum: 0x" +
                            value.Data.UsageMax.ToString("X4") + "\r\n");

                        Log_RTB.AppendText(
                            "Data Index Minimum: " +
                            value.Data.DataIndexMin + "\r\n");

                        Log_RTB.AppendText(
                            "Data Index Maximum: " +
                            value.Data.DataIndexMax + "\r\n");
                    }
                    else
                    {
                        Log_RTB.AppendText(
                            "Usage: 0x" +
                            value.Data.Usage.ToString("X4") + "\r\n");

                        Log_RTB.AppendText(
                            "Data Index: " +
                            value.Data.DataIndex + "\r\n");
                    }
                }
            }
            catch (Exception ex)
            {
                Log_RTB.AppendText(
                    "VALUE CAPS ERROR: " + ex.Message + "\r\n");
            }
            finally
            {
                if (buffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
        }


        private void ReadPolarInputReports(CancellationToken token)
        {
            LogToForm("\r\n====================================");
            LogToForm("POLAR INPUT REPORT MONITOR");
            LogToForm("====================================");

            try
            {
                HidDevice polarDevice = null;

                // Find Polar RC3 GPS
                foreach (HidDevice device in DeviceList.Local.GetHidDevices())
                {
                    if (device.VendorID == POLAR_VENDOR_ID &&
                        device.ProductID == POLAR_PRODUCT_ID &&
                        device.GetMaxInputReportLength() == 64)
                    {
                        polarDevice = device;
                        break;
                    }
                }

                if (polarDevice == null)
                {
                    LogToForm("ERROR: Polar RC3 GPS not found.");
                    return;
                }

                LogToForm("Device: Polar RC3 GPS");
                LogToForm("Vendor ID: 0x0DA4");
                LogToForm("Product ID: 0x0006");
                LogToForm("Input Report ID: 0x11");
                LogToForm("Input Report Length: 64 bytes");

                HidStream stream;

                if (!polarDevice.TryOpen(out stream))
                {
                    LogToForm("ERROR: Cannot open Polar HID device.");
                    return;
                }

                using (stream)
                {
                    // Read timeout allows cancellation checks
                    stream.ReadTimeout = 500;

                    LogToForm("HID device opened successfully.");
                    LogToForm("Waiting for incoming reports...");
                    LogToForm("------------------------------------");

                    int reportCounter = 0;
                    int changedReportCount = 0;
                    int unchangedReportCount = 0;

                    byte[] report = new byte[
                        polarDevice.GetMaxInputReportLength()];

                    byte[] previousReport = null;

                    int[] byteChangeCounts = new int[64];

                    // Report timing
                    System.Diagnostics.Stopwatch reportTimer =
                        System.Diagnostics.Stopwatch.StartNew();

                    long previousReportTimestamp = 0;

                    while (!token.IsCancellationRequested)
                    {
                        try
                        {
                            int bytesRead = stream.Read(
                                report, 0, report.Length);

                            if (bytesRead <= 0)
                                continue;

                            // Validate Report ID
                            if (report[0] != POLAR_INPUT_REPORT_ID)
                            {
                                LogToForm(
                                    "Unexpected Report ID: 0x" +
                                    report[0].ToString("X2"));

                                continue;
                            }

                            // Capture timestamp only for valid reports
                            long currentTimestamp =
                                System.Diagnostics.Stopwatch.GetTimestamp();

                            reportCounter++;

                            LogToForm(
                                "\r\nTIME: " +
                                DateTime.Now.ToString("HH:mm:ss.fff"));

                            // Calculate interval between valid reports
                            if (previousReportTimestamp != 0)
                            {
                                double interval =
                                    (currentTimestamp - previousReportTimestamp) *
                                    1000.0 /
                                    System.Diagnostics.Stopwatch.Frequency;

                                LogToForm(
                                    "REPORT INTERVAL: " +
                                    interval.ToString("F1") + " ms");
                            }

                            previousReportTimestamp = currentTimestamp;

                            // First report establishes baseline
                            if (previousReport == null)
                            {
                                LogToForm("FIRST REPORT - BASELINE");

                                previousReport = new byte[bytesRead];

                                Array.Copy(
                                    report,
                                    previousReport,
                                    bytesRead);
                            }
                            else
                            {
                                bool changed = false;

                                int compareLength = Math.Min(
                                    bytesRead,
                                    previousReport.Length);

                                for (int i = 1; i < compareLength; i++)
                                {
                                    if (report[i] != previousReport[i])
                                    {
                                        changed = true;

                                        byteChangeCounts[i]++;

                                        LogToForm(
                                            "BYTE [" + i + "] CHANGED: " +
                                            previousReport[i].ToString("X2") +
                                            " -> " +
                                            report[i].ToString("X2"));
                                    }
                                }

                                if (changed)
                                {
                                    changedReportCount++;
                                }
                                else
                                {
                                    unchangedReportCount++;
                                }

                                // Save current report for next comparison
                                if (bytesRead != previousReport.Length)
                                {
                                    previousReport = new byte[bytesRead];
                                }

                                Array.Copy(
                                    report,
                                    previousReport,
                                    bytesRead);
                            }

                            // Convert report to hexadecimal
                            System.Text.StringBuilder hex =
                                new System.Text.StringBuilder();

                            for (int i = 0; i < bytesRead; i++)
                            {
                                hex.Append(report[i].ToString("X2"));
                                hex.Append(" ");
                            }

                            LogToForm(
                                "\r\nINPUT REPORT #" + reportCounter);

                            LogToForm(
                                "Report ID: 0x" +
                                report[0].ToString("X2"));

                            LogToForm(
                                "Bytes received: " + bytesRead);

                            LogToForm(hex.ToString());
                        }
                        catch (TimeoutException)
                        {
                            // Normal: no report received during timeout
                            // Return to loop and check cancellation
                        }
                    }

                    // Monitoring summary
                    LogToForm("\r\n====================================");
                    LogToForm("INPUT REPORT SUMMARY");
                    LogToForm("====================================");

                    LogToForm("\r\n--- BYTE CHANGE SUMMARY ---");

                    for (int i = 1; i < byteChangeCounts.Length; i++)
                    {
                        if (byteChangeCounts[i] > 0)
                        {
                            LogToForm(
                                "Byte [" + i + "] changes: " +
                                byteChangeCounts[i]);
                        }
                    }

                    LogToForm("------------------------------------");

                    LogToForm(
                        "Total reports received: " +
                        reportCounter);

                    LogToForm(
                        "Changed reports: " +
                        changedReportCount);

                    LogToForm(
                        "Unchanged reports: " +
                        unchangedReportCount);

                    LogToForm(
                        "Monitoring duration: " +
                        reportTimer.Elapsed);

                    LogToForm("Input report monitoring stopped.");
                }
            }
            catch (Exception ex)
            {
                LogToForm("INPUT REPORT ERROR: " + ex.Message);
            }
        }



        private async void Ireport_Btn_Click(object sender, EventArgs e)
        {
            // STOP LISTENING
            if (_isListening)
            {
                _isListening = false;

                Ireport_Btn.Text = "STOPPING...";
                Ireport_Btn.BackColor = Color.DarkOrange;
                Ireport_Btn.Enabled = false;

                if (_inputReportCts != null)
                {
                    _inputReportCts.Cancel();
                }

                LogToForm("Stopping input report monitor...");

                return;
            }

            // START LISTENING
            _isListening = true;

            Ireport_Btn.Text = "STOP LISTENING";
            Ireport_Btn.BackColor = Color.IndianRed;

            Ireport_Btn.ForeColor = Color.White;

            _inputReportCts = new CancellationTokenSource();

            CancellationTokenSource currentCts = _inputReportCts;

            LogToForm("\r\nStarting Polar Input Report monitor...");

            try
            {
                _inputReportTask = Task.Run(() =>
                    ReadPolarInputReports(currentCts.Token));

                await _inputReportTask;
            }
            catch (Exception ex)
            {
                LogToForm("MONITOR ERROR: " + ex.Message);
            }
            finally
            {
                if (ReferenceEquals(_inputReportCts, currentCts))
                {
                    _isListening = false;

                    currentCts.Dispose();

                    _inputReportCts = null;
                    _inputReportTask = null;

                    Ireport_Btn.Text = "START LISTENING";
                    Ireport_Btn.BackColor = Color.ForestGreen;
                    Ireport_Btn.ForeColor = Color.White;
                    Ireport_Btn.Enabled = true;

                    LogToForm("Input monitor inactive.");
                }
            }
        }

        private void ReadPolarOutputInfo()
        {
            LogToForm("\r\n====================================");
            LogToForm("POLAR OUTPUT REPORT ANALYZER");
            LogToForm("====================================");

            try
            {
                HidDevice polarDevice = null;

                foreach (HidDevice device in DeviceList.Local.GetHidDevices())
                {
                    if (device.VendorID == POLAR_VENDOR_ID &&
                        device.ProductID == POLAR_PRODUCT_ID)
                    {
                        polarDevice = device;
                        break;
                    }
                }

                if (polarDevice == null)
                {
                    LogToForm("ERROR: Polar RC3 GPS not found.");
                    return;
                }

                LogToForm("Device: Polar RC3 GPS");
                LogToForm("Vendor ID: 0x" +
                    polarDevice.VendorID.ToString("X4"));

                LogToForm("Product ID: 0x" +
                    polarDevice.ProductID.ToString("X4"));

                LogToForm("\r\n--- REPORT INFORMATION ---");

                int inputLength =
                    polarDevice.GetMaxInputReportLength();

                int outputLength =
                    polarDevice.GetMaxOutputReportLength();

                int featureLength =
                    polarDevice.GetMaxFeatureReportLength();

                LogToForm("Input Report Length: " + inputLength);
                LogToForm("Output Report Length: " + outputLength);
                LogToForm("Feature Report Length: " + featureLength);

                LogToForm("\r\n--- KNOWN REPORT IDS ---");

                LogToForm("Input Report ID: 0x11");
                LogToForm("Output Report ID: 0x01");
                LogToForm("Output Report ID: 0x02");

                LogToForm("\r\n--- OUTPUT REPORT STRUCTURE ---");

                LogToForm("Report ID 0x01:");
                LogToForm("Report Length: " + outputLength);
                LogToForm("Report Count: 63");
                LogToForm("Bit Size: 8");
                LogToForm("Usage Page: 0xFF00");

                LogToForm("");

                LogToForm("Report ID 0x02:");
                LogToForm("Report Length: " + outputLength);
                LogToForm("Report Count: 2");
                LogToForm("Bit Size: 8");
                LogToForm("Usage Page: 0xFF00");

                LogToForm("\r\n--- DEVICE ACCESS ---");

                LogToForm(
                    "This analyzer does not send any Output Reports.");

                LogToForm(
                    "No commands have been transmitted to the watch.");

                LogToForm("\r\nOutput report analysis completed.");
            }
            catch (Exception ex)
            {
                LogToForm("OUTPUT ANALYSIS ERROR: " + ex.Message);
            }
        }

        private void ReadOutputInfo_btn_Click(object sender, EventArgs e)
        {
            ReadPolarOutputInfo();
            ReadPolarHidCapabilities();
            ReadPolarOutputReportCapabilities();
        }

        private void ReadPolarOutputReportCapabilities()
        {
            LogToForm("\r\n====================================");
            LogToForm("POLAR OUTPUT REPORT CAPABILITIES");
            LogToForm("====================================");

            IntPtr preparsedData = IntPtr.Zero;

            try
            {
                HidDevice polarDevice = null;

                foreach (HidDevice device in DeviceList.Local.GetHidDevices())
                {
                    if (device.VendorID == POLAR_VENDOR_ID &&
                        device.ProductID == POLAR_PRODUCT_ID)
                    {
                        polarDevice = device;
                        break;
                    }
                }

                if (polarDevice == null)
                {
                    LogToForm("ERROR: Polar RC3 GPS not found.");
                    return;
                }

                LogToForm("Device: Polar RC3 GPS");
                LogToForm("Vendor ID: 0x0DA4");
                LogToForm("Product ID: 0x0006");

                string devicePath = polarDevice.DevicePath;

                LogToForm("Device Path: " + devicePath);

                // Open HID device
                using (SafeFileHandle handle = CreateFile(
                    devicePath,
                    0,
                    FILE_SHARE_READ | FILE_SHARE_WRITE,
                    IntPtr.Zero,
                    OPEN_EXISTING,
                    FILE_FLAG_OVERLAPPED,
                    IntPtr.Zero))
                {
                    if (handle == null || handle.IsInvalid)
                    {
                        LogToForm(
                            "ERROR: Cannot open HID device. Windows error: " +
                            Marshal.GetLastWin32Error());

                        return;
                    }

                    LogToForm("HID device opened successfully.");

                    // Get native Windows handle
                    IntPtr nativeHandle = handle.DangerousGetHandle();

                    if (!HidD_GetPreparsedData(
                        nativeHandle,
                        out preparsedData))
                    {
                        LogToForm("ERROR: Cannot get preparsed data.");
                        return;
                    }

                    HIDP_CAPS caps;

                    int status = HidP_GetCaps(
                        preparsedData,
                        out caps);

                    if (status != HIDP_STATUS_SUCCESS)
                    {
                        LogToForm(
                            "ERROR: HidP_GetCaps failed. Status: 0x" +
                            status.ToString("X8"));

                        return;
                    }

                    LogToForm("\r\n--- HID REPORT INFORMATION ---");

                    LogToForm("Usage Page: 0x" +
                        caps.UsagePage.ToString("X4"));

                    LogToForm("Usage: 0x" +
                        caps.Usage.ToString("X4"));

                    LogToForm("Input Report Length: " +
                        caps.InputReportByteLength);

                    LogToForm("Output Report Length: " +
                        caps.OutputReportByteLength);

                    LogToForm("Feature Report Length: " +
                        caps.FeatureReportByteLength);

                    ReadOutputValueCaps(
                        preparsedData,
                        HIDP_REPORT_TYPE.HidP_Output,
                        caps.NumberOutputValueCaps);

                    ReadOutputButtonCaps(
                        preparsedData,
                        HIDP_REPORT_TYPE.HidP_Output,
                        caps.NumberOutputButtonCaps);

                    LogToForm("\r\n====================================");
                    LogToForm("OUTPUT CAPABILITIES READ COMPLETED");
                    LogToForm("No Output Reports transmitted.");
                    LogToForm("====================================");
                }
            }
            catch (Exception ex)
            {
                LogToForm(
                    "OUTPUT CAPABILITY ERROR: " + ex.Message);
            }
            finally
            {
                if (preparsedData != IntPtr.Zero)
                {
                    HidD_FreePreparsedData(preparsedData);
                }
            }
        }

        private void ReadOutputValueCaps(
            IntPtr preparsedData,
            HIDP_REPORT_TYPE reportType,
            ushort numberOfCaps)
        {
            LogToForm("\r\n--- OUTPUT VALUE CAPS ---");

            LogToForm("Number of value caps: " + numberOfCaps);

            if (numberOfCaps == 0)
                return;

            int structureSize = Marshal.SizeOf(typeof(HIDP_VALUE_CAPS));

            IntPtr buffer = Marshal.AllocHGlobal(
                structureSize * numberOfCaps);

            try
            {
                ushort count = numberOfCaps;

                int status = HidP_GetValueCaps(
                    (int)reportType,
                    buffer,
                    ref count,
                    preparsedData);

                if (status != HIDP_STATUS_SUCCESS)
                {
                    LogToForm("ERROR: HidP_GetValueCaps failed.");
                    LogToForm("Status: 0x" + status.ToString("X8"));
                    return;
                }

                LogToForm("Returned capabilities: " + count);

                for (int i = 0; i < count; i++)
                {
                    IntPtr itemPtr = IntPtr.Add(
                        buffer,
                        i * structureSize);

                    HIDP_VALUE_CAPS valueCaps =
                        (HIDP_VALUE_CAPS)Marshal.PtrToStructure(
                            itemPtr,
                            typeof(HIDP_VALUE_CAPS));

                    LogToForm("\r\nValue Capability #" + (i + 1));

                    LogToForm("Usage Page: 0x" +
                        valueCaps.UsagePage.ToString("X4"));

                    LogToForm("Report ID: 0x" +
                        valueCaps.ReportID.ToString("X2"));

                    LogToForm("Bit Size: " +
                        valueCaps.BitSize);

                    LogToForm("Report Count: " +
                        valueCaps.ReportCount);

                    LogToForm("Link Collection: " +
                        valueCaps.LinkCollection);

                    LogToForm("Link Usage: 0x" +
                        valueCaps.LinkUsage.ToString("X4"));

                    LogToForm("Is Range: " +
                        valueCaps.IsRange);

                    LogToForm("Is Absolute: " +
                        valueCaps.IsAbsolute);

                    LogToForm("Has Null: " +
                        valueCaps.HasNull);

                    LogToForm("Logical Minimum: " +
                        valueCaps.LogicalMin);

                    LogToForm("Logical Maximum: " +
                        valueCaps.LogicalMax);

                    LogToForm("Physical Minimum: " +
                        valueCaps.PhysicalMin);

                    LogToForm("Physical Maximum: " +
                        valueCaps.PhysicalMax);

                    if (!valueCaps.IsRange)
                    {
                        LogToForm("Usage: 0x" +
                            valueCaps.Data.Usage.ToString("X4"));

                        LogToForm("Data Index: " +
                            valueCaps.Data.DataIndex);
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private void ReadOutputButtonCaps(
            IntPtr preparsedData,
            HIDP_REPORT_TYPE reportType,
            ushort numberOfCaps)
        {
            LogToForm("\r\n--- OUTPUT BUTTON CAPS ---");

            LogToForm("Number of button caps: " + numberOfCaps);

            if (numberOfCaps == 0)
            {
                LogToForm("No output button capabilities.");
                return;
            }

            int structureSize = Marshal.SizeOf(typeof(HIDP_BUTTON_CAPS));

            IntPtr buffer = Marshal.AllocHGlobal(
                structureSize * numberOfCaps);

            try
            {
                ushort count = numberOfCaps;

                int status = HidP_GetButtonCaps(
                    reportType,
                    buffer,
                    ref count,
                    preparsedData);

                if (status != HIDP_STATUS_SUCCESS)
                {
                    LogToForm("ERROR: HidP_GetButtonCaps failed.");
                    LogToForm("Status: 0x" + status.ToString("X8"));
                    return;
                }

                LogToForm("Returned capabilities: " + count);

                for (int i = 0; i < count; i++)
                {
                    IntPtr itemPtr = IntPtr.Add(
                        buffer,
                        i * structureSize);

                    HIDP_BUTTON_CAPS buttonCaps =
                        (HIDP_BUTTON_CAPS)Marshal.PtrToStructure(
                            itemPtr,
                            typeof(HIDP_BUTTON_CAPS));

                    LogToForm("\r\nButton Capability #" + (i + 1));

                    LogToForm("Usage Page: 0x" +
                        buttonCaps.UsagePage.ToString("X4"));

                    LogToForm("Report ID: 0x" +
                        buttonCaps.ReportID.ToString("X2"));

                    LogToForm("Link Collection: " +
                        buttonCaps.LinkCollection);

                    LogToForm("Is Range: " +
                        buttonCaps.IsRange);

                    LogToForm("Is Absolute: " +
                        buttonCaps.IsAbsolute);

                    if (!buttonCaps.IsRange)
                    {
                        LogToForm("Usage: 0x" +
                            buttonCaps.Data.Usage.ToString("X4"));

                        LogToForm("Data Index: " +
                            buttonCaps.Data.DataIndex);
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }



        // ============================================================
        // POLAR RC3 GPS - FTP ROOT DIRECTORY TEST
        // ============================================================

        private const int FTP_VENDOR_ID = 0x0DA4;
        private const int FTP_PRODUCT_ID = 0x0006;

        private const int FTP_PACKET_LENGTH = 64;

        private const byte FTP_REQUEST_ID = 0x01;
        private const byte FTP_RESPONSE_ID = 0x11;


        // ============================================================
        // BUTTON CLICK
        // ============================================================

        /*
        private async void FTP_Test_Btn_Click(object sender, EventArgs e)
        {
            FTP_Test_Btn.Enabled = false;

            LogToForm("");
            LogToForm("====================================");
            LogToForm("POLAR RC3 FTP DIRECTORY TEST");
            LogToForm("====================================");

            try
            {
                await Task.Run(() => TestPolarFtpRoot());
            }
            catch (Exception ex)
            {
                LogToForm("FTP TEST ERROR: " + ex.Message);
            }
            finally
            {
                FTP_Test_Btn.Enabled = true;
            }
        }
        */

        // ============================================================
        // MAIN FTP TEST
        // ============================================================


        private void TestPolarFtpRoot()
        {
            HidDevice polarDevice = null;

            foreach (HidDevice device in DeviceList.Local.GetHidDevices())
            {
                if (device.VendorID == FTP_VENDOR_ID &&
                    device.ProductID == FTP_PRODUCT_ID)
                {
                    polarDevice = device;
                    break;
                }
            }

            if (polarDevice == null)
            {
                LogToForm("ERROR: Polar RC3 GPS not found.");
                return;
            }

            LogToForm("====================================");
            LogToForm("POLAR RC3 FTP DIRECTORY TEST");
            LogToForm("====================================");

            LogToForm("Device: " + polarDevice.GetProductName());
            LogToForm("VID: " + polarDevice.VendorID.ToString("X4"));
            LogToForm("PID: " + polarDevice.ProductID.ToString("X4"));

            int inputLength = polarDevice.GetMaxInputReportLength();
            int outputLength = polarDevice.GetMaxOutputReportLength();

            LogToForm("Input report length: " + inputLength);
            LogToForm("Output report length: " + outputLength);

            if (inputLength != FTP_PACKET_LENGTH ||
                outputLength != FTP_PACKET_LENGTH)
            {
                LogToForm("ERROR: Unexpected HID report lengths.");
                return;
            }

            HidStream stream;

            if (!polarDevice.TryOpen(out stream))
            {
                LogToForm("ERROR: Cannot open Polar HID device.");
                return;
            }

            using (stream)
            {
                stream.ReadTimeout = 2000;
                stream.WriteTimeout = 2000;

                LogToForm("HID device opened successfully.");


                // TEST: Polar RC3 FTP paths
                TestPolarFtpPaths(stream); //rem after test
                return;  //rem after test

                Thread.Sleep(1000);

                byte[] request = BuildFtpDirectoryRequest("/");

                LogToForm("");
                LogToForm("--- FTP REQUEST ---");
                LogToForm("Request length: " + request.Length);
                LogToForm(BitConverter.ToString(request));

                LogToForm("Sending FTP request...");

                stream.Write(request, 0, request.Length);

                LogToForm("Request transmitted.");
                LogToForm("Waiting for response packets...");

                byte[] response = ReadPolarFtpResponse(stream);

                LogToForm("");
                LogToForm("--- COMPLETE FTP RESPONSE ---");
                LogToForm("Response length: " + response.Length);
                LogToForm(BitConverter.ToString(response));

                LogToForm("");
                LogToForm("--- DECODING DIRECTORY ---");

                if (response.Length == FTP_PACKET_LENGTH &&
                    response[0] == FTP_RESPONSE_ID)
                {
                    LogToForm(
                        "Diagnostic HID frame received.");

                    LogToForm(
                        "Skipping Protobuf decoding because " +
                        "transport response is not validated.");

                    return;
                }

                LogToForm("");
                LogToForm("====================================");
                LogToForm("POLAR RC3 ROOT DIRECTORY");
                LogToForm("====================================");

                LogToForm("FTP TEST COMPLETED.");
            }
        }



        // ============================================================
        // BUILD FTP REQUEST
        // ============================================================

        private byte[] BuildFtpDirectoryRequest(string path)
        {
            byte[] pathBytes = Encoding.UTF8.GetBytes(path);

            // Protobuf:
            // Field 1 = GET (0)
            // Field 2 = path

            List<byte> protobuf = new List<byte>();

            protobuf.Add(0x08);
            protobuf.Add(0x00);

            protobuf.Add(0x12);
            protobuf.Add((byte)pathBytes.Length);

            protobuf.AddRange(pathBytes);

            byte[] protobufData = protobuf.ToArray();

            // Two-byte little-endian length prefix

            List<byte> requestData = new List<byte>();

            requestData.Add(
                (byte)(protobufData.Length & 0xFF));

            requestData.Add(
                (byte)((protobufData.Length >> 8) & 0xFF));

            requestData.AddRange(protobufData);

            byte[] packet = new byte[FTP_PACKET_LENGTH];

            packet[0] = FTP_REQUEST_ID;

            packet[1] = (byte)((requestData.Count + 2) << 2);

            packet[2] = 0x00;

            Array.Copy(
                requestData.ToArray(),
                0,
                packet,
                3,
                requestData.Count);

            return packet;
        }

        private byte[] ReadPolarFtpResponse(HidStream stream)  //Diag version
        {
            List<byte> response = new List<byte>();

            byte[] packet = new byte[FTP_PACKET_LENGTH];

            Stopwatch timeout = Stopwatch.StartNew();

            LogToForm("Waiting for RC3 FTP response...");

            while (timeout.ElapsedMilliseconds < 30000)
            {
                int bytesRead;

                try
                {
                    bytesRead = stream.Read(
                        packet, 0, packet.Length);
                }
                catch (TimeoutException)
                {
                    continue;
                }

                if (bytesRead < 3)
                {
                    LogToForm("Short packet: " + bytesRead);
                    continue;
                }

                LogToForm("");
                LogToForm("=== RC3 RAW FRAME ===");

                LogToForm(
                    BitConverter.ToString(packet, 0, bytesRead));

                LogToForm("Report ID: 0x" +
                    packet[0].ToString("X2"));

                LogToForm("Length/flags: 0x" +
                    packet[1].ToString("X2"));

                LogToForm("Packet number: 0x" +
                    packet[2].ToString("X2"));

                LogToForm("Length field: " +
                    (packet[1] >> 2));

                LogToForm("Has more: " +
                    ((packet[1] & 0x01) != 0));

                LogToForm("Notification: " +
                    ((packet[1] & 0x02) != 0));

                if (packet[0] != FTP_RESPONSE_ID)
                {
                    LogToForm("Unexpected report ID.");
                    continue;
                }


                if (bytesRead < 5)
                {
                    LogToForm("Frame too short for status inspection.");
                    continue;
                }

                LogToForm("Byte 3: 0x" +
                    packet[3].ToString("X2"));

                LogToForm("Byte 4: 0x" +
                    packet[4].ToString("X2"));

                LogToForm("Bytes 5-63:");

                LogToForm(
                    BitConverter.ToString(packet, 5, 59));

                // Älä tulkitse statuskoodia vielä.
                // Selvitetään ensin todellinen kehysrakenne.

                LogToForm("");
                LogToForm("Diagnostic frame captured.");
                LogToForm("No ACK sent.");
                LogToForm("No payload decoding attempted.");

                return packet;
            }

            throw new TimeoutException(
                "RC3 FTP response timeout.");
        }



        // ============================================================
        // FTP ERROR CODES
        // ============================================================

        private string GetPolarFtpError(byte code)
        {
            switch (code)
            {
                case 0: return "OPERATION_SUCCEEDED";
                case 1: return "REBOOTING";
                case 2: return "TRY_AGAIN";

                case 100: return "UNIDENTIFIED_HOST_ERROR";
                case 101: return "INVALID_COMMAND";
                case 102: return "INVALID_PARAMETER";
                case 103: return "NO_SUCH_FILE_OR_DIRECTORY";
                case 104: return "DIRECTORY_EXISTS";
                case 105: return "FILE_EXISTS";
                case 106: return "OPERATION_NOT_PERMITTED";
                case 107: return "NO_SUCH_USER";
                case 108: return "TIMEOUT";

                case 200: return "UNIDENTIFIED_DEVICE_ERROR";
                case 201: return "NOT_IMPLEMENTED";
                case 202: return "SYSTEM_BUSY";
                case 203: return "INVALID_CONTENT";
                case 204: return "CHECKSUM_FAILURE";
                case 205: return "DISK_FULL";
                case 206: return "PREREQUISITE_NOT_MET";
                case 207: return "INSUFFICIENT_BUFFER";
                case 208: return "WAIT_FOR_IDLING";

                default:
                    return "UNKNOWN_POLAR_ERROR_" + code;
            }
        }


        // ============================================================
        // FTP DIRECTORY ENTRY
        // ============================================================

        private class PolarFtpEntry
        {
            public string Name { get; set; }

            public ulong Size { get; set; }
        }


        // ============================================================
        // PARSE FTP DIRECTORY
        // ============================================================

        private List<PolarFtpEntry> ParsePolarFtpDirectory(byte[] data)
        {
            List<PolarFtpEntry> entries =
                new List<PolarFtpEntry>();

            int position = 0;

            while (position < data.Length)
            {
                ulong tag = ReadProtobufVarint(
                    data,
                    ref position);

                int fieldNumber = (int)(tag >> 3);

                int wireType = (int)(tag & 7);

                if (fieldNumber == 1 && wireType == 2)
                {
                    int length = checked((int)ReadProtobufVarint(
                        data,
                        ref position));

                    if (length < 0 ||
                        position + length > data.Length)
                    {
                        throw new Exception(
                            "Invalid directory entry length.");
                    }

                    byte[] entryData = new byte[length];

                    Array.Copy(
                        data,
                        position,
                        entryData,
                        0,
                        length);

                    position += length;

                    entries.Add(
                        ParsePolarFtpEntry(entryData));
                }
                else
                {
                    SkipProtobufField(
                        data,
                        ref position,
                        wireType);
                }
            }

            return entries;
        }


        // ============================================================
        // PARSE FTP ENTRY
        // ============================================================

        private PolarFtpEntry ParsePolarFtpEntry(byte[] data)
        {
            PolarFtpEntry entry = new PolarFtpEntry
            {
                Name = "",
                Size = 0
            };

            int position = 0;

            while (position < data.Length)
            {
                ulong tag = ReadProtobufVarint(
                    data,
                    ref position);

                int fieldNumber = (int)(tag >> 3);

                int wireType = (int)(tag & 7);

                if (fieldNumber == 1 && wireType == 2)
                {
                    int length = checked((int)ReadProtobufVarint(
                        data,
                        ref position));

                    if (length < 0 ||
                        position + length > data.Length)
                    {
                        throw new Exception(
                            "Invalid filename length.");
                    }

                    entry.Name = Encoding.UTF8.GetString(
                        data,
                        position,
                        length);

                    position += length;
                }
                else if (fieldNumber == 2 && wireType == 0)
                {
                    entry.Size = ReadProtobufVarint(
                        data,
                        ref position);
                }
                else
                {
                    SkipProtobufField(
                        data,
                        ref position,
                        wireType);
                }
            }

            return entry;
        }


        // ============================================================
        // PROTOBUF VARINT
        // ============================================================

        private ulong ReadProtobufVarint(
            byte[] data,
            ref int position)
        {
            ulong result = 0;

            int shift = 0;

            while (position < data.Length && shift < 64)
            {
                byte value = data[position++];

                if (shift == 63 && (value & 0xFE) != 0)
                {
                    throw new Exception(
                        "Protobuf varint overflow.");
                }

                result |= ((ulong)(value & 0x7F)) << shift;

                if ((value & 0x80) == 0)
                {
                    return result;
                }

                shift += 7;
            }

            throw new Exception("Invalid Protobuf varint.");
        }


        // ============================================================
        // SKIP UNKNOWN PROTOBUF FIELD
        // ============================================================

        private void SkipProtobufField(
            byte[] data,
            ref int position,
            int wireType)
        {
            switch (wireType)
            {
                case 0:
                    ReadProtobufVarint(data, ref position);
                    break;

                case 1:
                    position += 8;
                    break;

                case 2:
                    {
                        int length = checked((int)ReadProtobufVarint(
                            data,
                            ref position));

                        if (length < 0 ||
                            position + length > data.Length)
                        {
                            throw new Exception(
                                "Invalid Protobuf field length.");
                        }

                        position += length;
                        break;
                    }

                case 5:
                    position += 4;
                    break;

                default:
                    throw new Exception(
                        "Unsupported Protobuf wire type: " +
                        wireType);
            }

            if (position > data.Length)
            {
                throw new Exception(
                    "Protobuf field exceeds response length.");
            }
        }
        //---------------


        private void InspectAllPolarHidInterfaces()
        {
            LogToForm("");
            LogToForm("====================================");
            LogToForm("ALL POLAR HID INTERFACES");
            LogToForm("====================================");

            try
            {
                var devices = DeviceList.Local.GetHidDevices();

                int count = 0;

                foreach (HidDevice device in devices)
                {
                    if (device.VendorID != 0x0DA4)
                        continue;

                    count++;

                    LogToForm("");
                    LogToForm("--- POLAR INTERFACE #" + count + " ---");

                    LogToForm("VID: " +
                        device.VendorID.ToString("X4"));

                    LogToForm("PID: " +
                        device.ProductID.ToString("X4"));

                    LogToForm("Device path: " +
                        device.DevicePath);

                    LogToForm("Manufacturer: " +
                        device.GetManufacturer());

                    LogToForm("Product: " +
                        device.GetProductName());

                    LogToForm("Input length: " +
                        device.GetMaxInputReportLength());

                    LogToForm("Output length: " +
                        device.GetMaxOutputReportLength());

                    LogToForm("Feature length: " +
                        device.GetMaxFeatureReportLength());

                    IntPtr preparsedData = IntPtr.Zero;

                    try
                    {
                        using (SafeFileHandle handle = CreateFile(
                            device.DevicePath,
                            0,
                            FILE_SHARE_READ | FILE_SHARE_WRITE,
                            IntPtr.Zero,
                            OPEN_EXISTING,
                            0,
                            IntPtr.Zero))
                        {
                            if (handle.IsInvalid)
                            {
                                LogToForm("Cannot open HID interface.");
                            }
                            else if (HidD_GetPreparsedData(
                                handle.DangerousGetHandle(),
                                out preparsedData))
                            {
                                HIDP_CAPS caps;

                                int status = HidP_GetCaps(
                                    preparsedData,
                                    out caps);

                                if (status == HIDP_STATUS_SUCCESS)
                                {
                                    LogToForm("Usage Page: 0x" +
                                        caps.UsagePage.ToString("X4"));

                                    LogToForm("Usage: 0x" +
                                        caps.Usage.ToString("X4"));

                                    LogToForm("Input report: " +
                                        caps.InputReportByteLength);

                                    LogToForm("Output report: " +
                                        caps.OutputReportByteLength);
                                }
                                else
                                {
                                    LogToForm("HidP_GetCaps failed: 0x" +
                                        status.ToString("X8"));
                                }
                            }
                            else
                            {
                                LogToForm("HidD_GetPreparsedData failed.");
                            }
                        }
                    }
                    finally
                    {
                        if (preparsedData != IntPtr.Zero)
                            HidD_FreePreparsedData(preparsedData);
                    }
                }

                LogToForm("");
                LogToForm("Total Polar HID interfaces: " + count);
            }
            catch (Exception ex)
            {
                LogToForm("ERROR: " + ex.Message);
            }
        }

        private void InspHID_Btn_Click(object sender, EventArgs e)
        {
            InspectAllPolarHidInterfaces();
        }

        private void LogHidReportInfo(HidDevice device)
        {
            LogToForm("HID DEVICE INFORMATION");
            LogToForm($"Device: {device.DevicePath}");
            LogToForm($"VID: {device.VendorID:X4}");
            LogToForm($"PID: {device.ProductID:X4}");
            LogToForm($"Input report length: {device.GetMaxInputReportLength()}");
            LogToForm($"Output report length: {device.GetMaxOutputReportLength()}");
            LogToForm($"Feature report length: {device.GetMaxFeatureReportLength()}");
        }

        private static bool IsPolarPacketEnd(byte[] packet)
        {
            if (packet == null || packet.Length < 2)
                throw new ArgumentException("Invalid Polar packet");

            return (packet[1] & 0x03) != 0x01;
        }

        private static byte[] GeneratePolarAck(byte packetNumber)
        {
            return new byte[]
            {
        0x01,
        0x05,
        packetNumber
            };
        }

        private void TestPolarPath(HidStream stream, string path)
        {
            LogToForm("");
            LogToForm("================================");
            LogToForm("TEST PATH: " + path);
            LogToForm("================================");

            byte[] request = BuildFtpDirectoryRequest(path);

            LogToForm("TX: " + BitConverter.ToString(request));

            stream.Write(request, 0, request.Length);

            try
            {
                byte[] response = ReadPolarFtpResponse(stream);

                LogToForm("RX: " +
                    BitConverter.ToString(response));
            }
            catch (Exception ex)
            {
                LogToForm("ERROR: " + ex.Message);
            }
        }

 


        private void TestPolarFtpPaths(HidStream stream)
        {
            LogToForm("");
            LogToForm("====================================");
            LogToForm("POLAR RC3 HID INITIAL STATE TEST");
            LogToForm("====================================");

            int originalTimeout = stream.ReadTimeout;

            try
            {
                // Lyhyt timeout mahdollistaa jatkuvan kuuntelun.
                stream.ReadTimeout = 100;

                byte[] response = new byte[64];

                // TEST 1: Listen before sending anything
                LogToForm("");
                LogToForm("TEST 1: PASSIVE HID LISTENING");
                LogToForm("Listening for 2 seconds...");
                LogToForm("No commands will be transmitted.");

                int beforeCount = ReadHidForDuration(
                    stream, response, 2000, "BEFORE");

                LogToForm(
                    "Packets before request: " + beforeCount);

                // TEST 2: Send original /U/ request
                LogToForm("");
                LogToForm("TEST 2: SEND /U/ REQUEST");

                byte[] request =
                    BuildFtpDirectoryRequest("/U/");

                LogToForm(
                    "TX: " +
                    BitConverter.ToString(request));

                stream.Write(request, 0, request.Length);

                LogToForm("Request transmitted.");

                // TEST 3: Listen after request
                LogToForm("");
                LogToForm("TEST 3: POST-REQUEST HID LISTENING");
                LogToForm("Listening for 3 seconds...");

                int afterCount = ReadHidForDuration(
                    stream, response, 3000, "AFTER");

                LogToForm(
                    "Packets after request: " + afterCount);

                // Summary
                LogToForm("");
                LogToForm("====================================");
                LogToForm("TEST SUMMARY");
                LogToForm("====================================");

                LogToForm(
                    "Before request: " + beforeCount);

                LogToForm(
                    "After request: " + afterCount);

                if (beforeCount > 0)
                {
                    LogToForm(
                        "RESULT: Device sends data without a command.");
                }
                else if (afterCount > 0)
                {
                    LogToForm(
                        "RESULT: Data received after /U/ request.");
                }
                else
                {
                    LogToForm(
                        "RESULT: No HID data received.");
                }
            }
            catch (Exception ex)
            {
                LogToForm(
                    "HID TEST ERROR: " + ex.Message);
            }
            finally
            {
                stream.ReadTimeout = originalTimeout;
            }

            LogToForm("");
            LogToForm("HID TEST COMPLETED.");
        }


        private int ReadHidForDuration(
            HidStream stream,
            byte[] buffer,
            int durationMs,
            string phase)
        {
            var stopwatch =
                System.Diagnostics.Stopwatch.StartNew();

            int packetCount = 0;

            while (stopwatch.ElapsedMilliseconds < durationMs)
            {
                try
                {
                    int bytesRead = stream.Read(
                        buffer,
                        0,
                        buffer.Length);

                    if (bytesRead > 0)
                    {
                        packetCount++;

                        LogToForm(
                            "[" + phase + "] Packet #" +
                            packetCount);

                        LogToForm(
                            "Length: " + bytesRead);

                        LogToForm(
                            "RX: " +
                            BitConverter.ToString(
                                buffer, 0, bytesRead));
                    }
                }
                catch (TimeoutException)
                {
                    // Ei dataa tällä lukukerralla.
                    // Jatketaan kuuntelua.
                }
            }

            stopwatch.Stop();

            LogToForm(
                "[" + phase + "] Listening finished.");

            return packetCount;
        }


        private void SendRawPolarHexCommand(HidStream stream, string hexString)
        {
            string cleanHex = hexString.Replace(" ", "").Replace("-", "").Trim();

            // Windows HID vaatii aina täyden 64 tavun puskurin (loput täyttyvät automaattisesti 0x00)
            byte[] packet = new byte[64];
            int byteCount = Math.Min(cleanHex.Length / 2, 64);

            for (int i = 0; i < byteCount; i++)
            {
                packet[i] = Convert.ToByte(cleanHex.Substring(i * 2, 2), 16);
            }

            LogToForm("TX: " + BitConverter.ToString(packet, 0, Math.Max(byteCount, 5)));
            stream.Write(packet, 0, packet.Length);

            byte[] rxBuffer = new byte[64];

            try
            {
                while (true)
                {
                    int read = stream.Read(rxBuffer, 0, rxBuffer.Length);
                    if (read > 0)
                    {
                        LogToForm("RX: " + BitConverter.ToString(rxBuffer, 0, read));
                    }
                }
            }
            catch (TimeoutException)
            {
                // Kaikki tämän komennon vastauspaketit (1 tai useampi 64 tavun kehys) on luettu
            }
        }

        private async void test_btn_Click_1(object sender, EventArgs e)
        {
            RX_TX_Read_btn.Enabled = false;
            LogToForm("\r\n====================================");
            LogToForm("POLAR RC3 GPS FULL SEQUENCE TEST");
            LogToForm("====================================");

            string[] host2DeviceCommands = new string[]
            {
        // 1. Yhteyden herätys (Ping)
        "01000107",
        "01000107",
        "01000107",

        // 2. Kättely ja laitetiedot
        "0100035400",
        "0100035410",
        "0100035495",
        "01000354b0",
        "0100035442",
        "0100035493",
        "010003542f",
        "010003541501",
        "0100035433",
        "0100035431",
        "0100035438",
        "010003543a",
        "0100035435",
        "0100035436",
        "0100035440",
        "01000354e2",

        // 3. Harjoitusluettelon / otsikoiden haku (indeksit 0..4)
        "01000454d0",
        "01000454d00001",
        "01000454d0",
        "01000454d00001",
        "01000454cb",
        "01000454d4",
        "01000454cb0001",
        "01000454d40001",
        "01000454cb0002",
        "01000454d40002",
        "01000454cb0003",
        "01000454d40003",
        "01000454cb0004",
        "01000454d40004",

        // 4. Tilan tarkistus
        "010003542f",
        "010003542f",
        "010003542f",
        "010003542f",
        "010003542f",
        "0100035400",

        // 5. Harjoituksen #1 tiedostokoon ja datan luku (0x01BE = 446 tavun lohkoissa)
        "01000a54b30000000000008401",
        "01000a54b30001000000008401",
        "01000454b20001",
        "01000a54b3000100000000be01",
        "01000a54b30001be010000be01",
        "01000a54b300017c030000be01",
        "01000a54b300013a050000be01",
        "01000a54b30001f8060000be01",
        "01000a54b30001b60800002301",

        // 6. Lopetus / synkronoinnin kuittaus
        "0100035401",
        "01000354c8",
        "01000354e7",
        "01000107",
        "01000354ae",
        "01000554b7000001"
            };

            try
            {
                await Task.Run(() =>
                {
                    HidDevice polarDevice = DeviceList.Local.GetHidDevices()
                        .FirstOrDefault(d => d.VendorID == POLAR_VENDOR_ID &&
                                             d.ProductID == POLAR_PRODUCT_ID &&
                                             d.GetMaxOutputReportLength() == 64);

                    if (polarDevice == null)
                    {
                        LogToForm("ERROR: Polar RC3 GPS not found.");
                        return;
                    }

                    if (!polarDevice.TryOpen(out HidStream stream))
                    {
                        LogToForm("ERROR: Cannot open Polar HID device.");
                        return;
                    }

                    using (stream)
                    {
                        stream.WriteTimeout = 2000;
                        stream.ReadTimeout = 300;

                        for (int i = 0; i < host2DeviceCommands.Length; i++)
                        {
                            LogToForm($"\r\n--- STEP {i + 1}/{host2DeviceCommands.Length} ---");
                            SendRawPolarHexCommand(stream, host2DeviceCommands[i]);
                        }

                        LogToForm("\r\n====================================");
                        LogToForm("SEQUENCE COMPLETED.");
                        LogToForm("====================================");
                    }
                });
            }
            catch (Exception ex)
            {
                LogToForm("SEQUENCE ERROR: " + ex.Message);
            }
            finally
            {
                RX_TX_Read_btn.Enabled = true;
            }
        }

        private byte[] ReadPolarCommandResponse(HidStream stream, byte[] commandPayload, byte expectedCmd1 = 0, byte expectedCmd2 = 0)
        {
            byte[] txPacket = (byte[])Array.CreateInstance(typeof(byte), 64);
            txPacket.SetValue((byte)0x01, 0); // Report ID
            txPacket.SetValue((byte)((commandPayload.Length >> 8) & 0xFF), 1);
            txPacket.SetValue((byte)(commandPayload.Length & 0xFF), 2);
            Array.Copy(commandPayload, 0, txPacket, 3, commandPayload.Length);

            stream.Write(txPacket, 0, txPacket.Length);

            List<byte> fullPayload = new List<byte>();
            byte[] rxBuffer = (byte[])Array.CreateInstance(typeof(byte), 64);
            bool collecting = (expectedCmd1 == 0 && expectedCmd2 == 0);

            Stopwatch sw = Stopwatch.StartNew();

            while (sw.ElapsedMilliseconds < 3000)
            {
                int read;
                try
                {
                    read = stream.Read(rxBuffer, 0, rxBuffer.Length);
                }
                catch (TimeoutException)
                {
                    if (fullPayload.Count > 0)
                        break;
                    continue;
                }

                if (read < 3 || !rxBuffer.GetValue(0).Equals((byte)0x11))
                    continue;

                bool hasMore = rxBuffer.GetValue(1).Equals((byte)0x01);
                int payloadLen = (byte)rxBuffer.GetValue(2);

                if (!collecting)
                {
                    if (payloadLen >= 2 &&
                        rxBuffer.GetValue(3).Equals(expectedCmd1) &&
                        rxBuffer.GetValue(4).Equals(expectedCmd2))
                    {
                        collecting = true;
                    }
                    else
                    {
                        continue;
                    }
                }

                for (int i = 0; i < payloadLen && (3 + i) < read; i++)
                {
                    fullPayload.Add((byte)rxBuffer.GetValue(3 + i));
                }

                if (!hasMore)
                    break;
            }

            return fullPayload.ToArray();
        }

        private bool DownloadExerciseToFile(HidStream stream, byte exerciseIndex)
        {
            stream.ReadTimeout = 1000;

            // 1. Haetaan harjoituksen yhteenveto-otsikko (54 CB)
            var cbCmd = new byte[] { 0x54, 0xCB, 0x00, exerciseIndex };
            var cbResp = ReadPolarCommandResponse(stream, cbCmd, 0x54, 0xCB);

            bool hasCb = (cbResp.Length >= 10 && cbResp.ElementAt(2) == 0x00);

            // 2. Avataan harjoituksen perustiedosto (tyyppi 0x00) ja kysytään koko (54 B2)
            var openCmd = new byte[] { 0x54, 0xB3, 0x00, exerciseIndex, 0x00, 0x00, 0x00, 0x00, 0x84, 0x01 };
            ReadPolarCommandResponse(stream, openCmd, 0x54, 0xB3);

            var sizeCmd = new byte[] { 0x54, 0xB2, 0x00, exerciseIndex };
            var sizeResp = ReadPolarCommandResponse(stream, sizeCmd, 0x54, 0xB2);

            if (sizeResp.Length < 7 || sizeResp.ElementAt(2) != 0x00)
            {
                return false;
            }

            uint totalBytes = BitConverter.ToUInt32(sizeResp, 3);
            if (totalBytes == 0 || totalBytes > 10 * 1024 * 1024)
            {
                return false;
            }

            int exerciseNumber = exerciseIndex + 1;
            LogToForm($"Ladataan harjoitus #{exerciseNumber} ({totalBytes} tavua)...");

            // 3. Ladataan perustiedosto (54 B3 00)
            List<byte> exerciseData = ReadPolarFileChunks(stream, 0x00, exerciseIndex, totalBytes);

            // 4. Ladataan erillinen GPS-reittitiedosto (tyyppi 0x01, kuten WebSync USB-sekvenssissä)
            List<byte> gpsFileData = new List<byte>();
            byte foundGpsType = 0;

            foreach (byte fileType in new byte[] { 0x01, 0x02, 0x03 })
            {
                // Lähetetään kellon vaatima alustusluku 0x0184 tavulle (tarkistamatta paluukoodia)
                var openGpsCmd = new byte[] { 0x54, 0xB3, fileType, exerciseIndex, 0x00, 0x00, 0x00, 0x00, 0x84, 0x01 };
                ReadPolarCommandResponse(stream, openGpsCmd, 0x54, 0xB3);

                // Kysytään tiedoston todellinen koko
                var gpsSizeCmd = new byte[] { 0x54, 0xB2, fileType, exerciseIndex };
                var gpsSizeResp = ReadPolarCommandResponse(stream, gpsSizeCmd, 0x54, 0xB2);

                if (gpsSizeResp.Length >= 7 && gpsSizeResp.ElementAt(2) == 0x00)
                {
                    uint gpsBytes = BitConverter.ToUInt32(gpsSizeResp, 3);
                    if (gpsBytes > 0 && gpsBytes < 10 * 1024 * 1024)
                    {
                        LogToForm($"  -> Löytyi GPS-datatiedosto (tyyppi 0x{fileType:X2}, {gpsBytes} tavua)!");
                        gpsFileData = ReadPolarFileChunks(stream, fileType, exerciseIndex, gpsBytes);
                        foundGpsType = fileType;
                        break;
                    }
                }
            }

            // 5. Tallennetaan kaikki yhteen .bin-tiedostoon: "RC3PKG02" + CB + B3 + GPS
            List<byte> package = new List<byte>();
            package.AddRange(Encoding.ASCII.GetBytes("RC3PKG02"));

            int cbLenToWrite = hasCb ? cbResp.Length : 0;
            package.AddRange(BitConverter.GetBytes(cbLenToWrite));
            if (hasCb)
            {
                package.AddRange(cbResp);
            }

            package.AddRange(BitConverter.GetBytes(exerciseData.Count));
            package.AddRange(exerciseData);

            package.AddRange(BitConverter.GetBytes(gpsFileData.Count));
            if (gpsFileData.Count > 0)
            {
                package.AddRange(gpsFileData);
            }

            string timestamp = hasCb ? ExtractTimestampFromCbHeader(cbResp.ToList()) : DateTime.Now.ToString("yyyyMMddHHmmss");
            string fileName = $"rc3_exercise_{exerciseNumber}_{timestamp}.bin";
            string outputPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);

            File.WriteAllBytes(outputPath, package.ToArray());
            LogToForm(gpsFileData.Count > 0
                ? $"-> Tallennettu: {fileName} (sisältää GPS-reitin, tyyppi 0x{foundGpsType:X2}, {gpsFileData.Count} tavua)"
                : $"-> Tallennettu: {fileName} (ei GPS-dataa)");

            LogToForm("");
            return true;
        }

        private string ExtractTimestampFromCbHeader(List<byte> cb)
        {
            // Etsitään CB-otsikosta päivämäärä (vuosi 12..35, kuukausi 1..12, päivä 1..31)
            for (int i = 3; i < cb.Count - 6; i++)
            {
                int y = cb[i];
                int m = cb[i + 1];
                int d = cb[i + 2];
                int h = cb[i + 3];
                int min = cb[i + 4];
                int s = cb[i + 5];

                if (y >= 12 && y <= 35 &&
                    m >= 1 && m <= 12 &&
                    d >= 1 && d <= 31 &&
                    h <= 23 && min <= 59 && s <= 59)
                {
                    return $"{(2000 + y):D4}{m:D2}{d:D2}{h:D2}{min:D2}{s:D2}";
                }
            }
            return DateTime.Now.ToString("yyyyMMddHHmmss");
        }

        private List<byte> ReadPolarFileChunks(HidStream stream, byte fileType, byte exerciseIndex, uint totalBytes)
        {
            List<byte> data = new List<byte>();
            uint offset = 0;
            const ushort chunkSize = 0x01BE;

            while (offset < totalBytes)
            {
                ushort bytesToRead = (ushort)Math.Min(chunkSize, totalBytes - offset);

                var readCmdList = new List<byte> { 0x54, 0xB3, fileType, exerciseIndex };
                readCmdList.AddRange(BitConverter.GetBytes(offset));
                readCmdList.AddRange(BitConverter.GetBytes(bytesToRead));

                var chunkResp = ReadPolarCommandResponse(stream, readCmdList.ToArray(), 0x54, 0xB3);

                if (chunkResp.Length > 3 && chunkResp.ElementAt(2) == 0x00)
                {
                    for (int i = 3; i < chunkResp.Length; i++)
                    {
                        data.Add(chunkResp.ElementAt(i));
                    }
                }
                else
                {
                    break;
                }

                offset += bytesToRead;
            }

            return data;
        }

        private async void Ex_to_file_Btn_Click(object sender, EventArgs e)
        {
            Ex_to_file_Btn.Enabled = false;
            Log_RTB.Clear();
            LogToForm("====================================");
            LogToForm("POLAR RC3 EXERCISE DOWNLOAD");
            LogToForm("====================================");

            try
            {
                await Task.Run(() =>
                {
                    HidDevice polarDevice = DeviceList.Local.GetHidDevices()
                        .FirstOrDefault(d => d.VendorID == POLAR_VENDOR_ID &&
                                             d.ProductID == POLAR_PRODUCT_ID &&
                                             d.GetMaxOutputReportLength() == 64);

                    if (polarDevice == null)
                    {
                        LogToForm("ERROR: Polar RC3 GPS not found.");
                        return;
                    }

                    if (!polarDevice.TryOpen(out HidStream stream))
                    {
                        LogToForm("ERROR: Cannot open Polar HID device.");
                        return;
                    }

                    using (stream)
                    {
                        stream.WriteTimeout = 2000;
                        stream.ReadTimeout = 1000;

                        LogToForm("Alustetaan yhteys kelloon...");
                        var initCmds = new List<string>
                {
                    "07", "5400", "542F", "541501", "5433", "5431",
                    "5438", "543A", "5435", "5436", "5440", "54E2",
                    "54D0", "54D00001", "542F", "5400"
                };

                        foreach (string hex in initCmds)
                        {
                            var cmdList = new List<byte>();
                            for (int i = 0; i < hex.Length; i += 2)
                            {
                                cmdList.Add(Convert.ToByte(hex.Substring(i, 2), 16));
                            }
                            ReadPolarCommandResponse(stream, cmdList.ToArray());
                        }

                        int downloadedCount = 0;
                        int emptyStreak = 0;

                        for (byte idx = 0; idx < 99; idx++)
                        {
                            bool success = DownloadExerciseToFile(stream, idx);
                            if (!success)
                            {
                                // Kokeillaan kerran uudelleen, jos kello mietti flash-muistia
                                Thread.Sleep(200);
                                success = DownloadExerciseToFile(stream, idx);
                            }

                            if (!success)
                            {
                                emptyStreak++;
                                if (emptyStreak >= 3)
                                {
                                    break; // 3 peräkkäistä tyhjää -> kaikki harjoitukset on haettu
                                }
                            }
                            else
                            {
                                emptyStreak = 0;
                                downloadedCount++;
                            }
                        }

                        LogToForm("------------------------------------");
                        LogToForm($"Valmis! Ladattiin yhteensä {downloadedCount} harjoitusta.");
                    }
                });
            }
            catch (Exception ex)
            {
                LogToForm("DOWNLOAD ERROR: " + ex.Message);
            }
            finally
            {
                Ex_to_file_Btn.Enabled = true;
            }
        }

        private void Ex_to_Log_Btn_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.InitialDirectory = AppDomain.CurrentDomain.BaseDirectory;
                ofd.Filter = "Polar RC3 Binary files (*.bin)|*.bin|All files (*.*)|*.*";
                ofd.Title = "Valitse purettava Polar RC3 .bin -tiedosto";

                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    Log_RTB.Clear();

                    try
                    {
                        var rawBytes = File.ReadAllBytes(ofd.FileName).ToList();
                        string fileName = Path.GetFileName(ofd.FileName);
                        DisplayPolarBinReport(rawBytes, fileName);
                    }
                    catch (Exception ex)
                    {
                        LogToForm($"VIRHE tiedoston lukemisessa: {ex.Message}");
                    }
                }
            }
        }

        private void DisplayPolarBinReport(List<byte> fileData, string fileName)
        {
            List<byte> b3List = ExtractB3Data(fileData);
            if (b3List.Count < 260)
            {
                LogToForm("VIRHE: Tiedosto on liian lyhyt.");
                return;
            }

            var d = b3List.ToArray();

            // 1. Lajin nimi (tavusta 124 alkaen, +1 ASCII)
            string sportName = DecodePolarObfuscatedSport(b3List);

            // 2. Päivämäärä ja aloitusaika (tavut 32..37)
            int year = 1920 + b3List.ElementAt(37);
            int month = b3List.ElementAt(36);
            int day = b3List.ElementAt(35);

            int startHour = BcdToInt(b3List.ElementAt(34));
            int startMin = BcdToInt(b3List.ElementAt(33));
            int startSec = BcdToInt(b3List.ElementAt(32));

            // 3. Harjoituksen kesto (tavut 28..31 BCD-muodossa)
            int durTenths = BcdToInt(b3List.ElementAt(28)) / 10;
            int durSec = BcdToInt(b3List.ElementAt(29));
            int durMin = BcdToInt(b3List.ElementAt(30));
            int durHour = BcdToInt(b3List.ElementAt(31));
            TimeSpan duration = new TimeSpan(0, durHour, durMin, durSec, durTenths * 100);

            // 4. Matka (tavut 4..7, yksikkö 1/16 metriä)
            uint distRaw = BitConverter.ToUInt32(d, 4);
            double distanceKm = distRaw / 16000.0;

            // 5. Nopeudet
            double avgSpeedKmh = duration.TotalHours > 0 ? (distanceKm / duration.TotalHours) : 0.0;
            double maxSpeedKmh = BitConverter.ToUInt16(d, 196) / 128.0;

            string avgPace = avgSpeedKmh > 0.1
                ? TimeSpan.FromMinutes(60.0 / avgSpeedKmh).ToString(@"mm\:ss") + " min/km"
                : "-";

            // 6. Sykkeet (tavut 10, 12, 14) ja kalorit (tavut 198..199)
            int avgHr = b3List.ElementAt(10);
            int minHr = b3List.ElementAt(12);
            int maxHr = b3List.ElementAt(14);
            ushort calories = BitConverter.ToUInt16(d, 198);

            // 7. Korkeustiedot (tavut 240..249)
            short maxAlt = BitConverter.ToInt16(d, 240);
            short avgAlt = BitConverter.ToInt16(d, 242);
            short minAlt = BitConverter.ToInt16(d, 244);
            ushort ascent = BitConverter.ToUInt16(d, 246);
            ushort descent = BitConverter.ToUInt16(d, 248);

            // Tulostetaan raportti loki-ikkunaan
            LogToForm("Polar RC3 GPS - Exercise report");
            LogToForm("--------------------------------");
            LogToForm($"File: {fileName}");
            LogToForm($"Sport: {sportName}\r\n");
            LogToForm($"Date: {year:D4}-{month:D2}-{day:D2}");
            LogToForm($"Start time: {startHour:D2}:{startMin:D2}:{startSec:D2}");
            LogToForm($"Duration: {durHour:D2}:{durMin:D2}:{durSec:D2}.{durTenths}");
            LogToForm(string.Format(CultureInfo.InvariantCulture, "Distance: {0:F2} km", distanceKm));
            LogToForm(string.Format(CultureInfo.InvariantCulture, "Average speed: {0:F1} km/h ({1})", avgSpeedKmh, avgPace));
            LogToForm(string.Format(CultureInfo.InvariantCulture, "Maximum speed: {0:F1} km/h", maxSpeedKmh));
            LogToForm($"Average heart rate: {avgHr} bpm");
            LogToForm($"Maximum heart rate: {maxHr} bpm");
            if (minHr > 0)
                LogToForm($"Minimum heart rate: {minHr} bpm");
            LogToForm($"Calories: {calories} kcal");
            LogToForm($"Altitude (Max / Avg / Min): {maxAlt} m / {avgAlt} m / {minAlt} m");
            LogToForm($"Ascent / Descent: +{ascent} m / -{descent} m");
        }

        private string DecodePolarObfuscatedSport(List<byte> b3Data)
        {
            if (b3Data.Count < 135) return "UNKNOWN";
            StringBuilder sb = new StringBuilder();

            // Ensimmäinen merkki tavussa 124 on siirretty -31 (0x33 + 31 = 'R', 0x24 + 31 = 'C')
            byte firstByte = b3Data.ElementAt(124);
            sb.Append((char)(firstByte + 31));

            // Loput merkit tavusta 125 eteenpäin ovat +1 ASCII-koodattuna (päättyvät 0xFF)
            for (int i = 125; i < Math.Min(b3Data.Count, 145); i++)
            {
                byte b = b3Data.ElementAt(i);
                if (b == 0xFF || b == 0x00)
                    break;
                sb.Append((char)(b - 1));
            }
            return sb.Length > 0 ? sb.ToString().Trim() : "UNKNOWN";
        }

        private int BcdToInt(byte bcd)
        {
            return ((bcd >> 4) * 10) + (bcd & 0x0F);
        }

        private int BcdOrBin(byte val)
        {
            // Jos heksan ylä- ja alanibble ovat <= 9 (BCD-muoto, kuten 0x14 -> 14), käytetään BCD:tä
            int hi = (val >> 4) & 0x0F;
            int lo = val & 0x0F;
            if (hi <= 2 && lo <= 9 && val >= 0x10)
                return (hi * 10) + lo;
            return val;
        }

        private List<byte> DecompressPolarLzssZeroInit(List<byte> src, int startOffset)
        {
            List<byte> output = new List<byte>();
            var ringBuffer = Enumerable.Repeat((byte)0x00, 4096).ToList();
            int ringPos = 0xFEE;

            int pos = startOffset;
            uint flags = 0;

            while (pos < src.Count)
            {
                flags >>= 1;
                if ((flags & 0x100) == 0)
                {
                    if (pos >= src.Count) break;
                    flags = (uint)(src[pos++] | 0xFF00);
                }

                if ((flags & 1) != 0)
                {
                    if (pos >= src.Count) break;
                    byte c = src[pos++];
                    output.Add(c);
                    ringBuffer[ringPos] = c;
                    ringPos = (ringPos + 1) & 0xFFF;
                }
                else
                {
                    if (pos + 1 >= src.Count) break;
                    int b1 = src[pos++];
                    int b2 = src[pos++];

                    int offset = b1 | ((b2 & 0xF0) << 4);
                    int length = (b2 & 0x0F) + 3;

                    for (int k = 0; k < length; k++)
                    {
                        byte c = ringBuffer[(offset + k) & 0xFFF];
                        output.Add(c);
                        ringBuffer[ringPos] = c;
                        ringPos = (ringPos + 1) & 0xFFF;
                    }
                }
            }
            return output;
        }

        private int FindPolarSummaryBlock(List<byte> data)
        {
            for (int i = 0; i < data.Count - 36; i++)
            {
                int y = data[i];
                int m = data[i + 1];
                int d = data[i + 2];
                int h = data[i + 3];
                int min = data[i + 4];
                int s = data[i + 5];

                if (y >= 12 && y <= 35 &&
                    m >= 1 && m <= 12 &&
                    d >= 1 && d <= 31 &&
                    h <= 23 && min <= 59 && s <= 59)
                {
                    if (data[i + 6] < 24 && data[i + 7] < 60 && data[i + 8] < 60)
                        return i;
                }
            }
            return -1;
        }

        private void ParseAndDisplayBinFile(List<byte> fileData, string fileName)
        {
            if (fileData == null || fileData.Count < 32)
            {
                LogToForm("VIRHE: Tiedosto on tyhjä tai vioittunut.");
                return;
            }

            LogToForm("Polar RC3 GPS - Exercise report");
            LogToForm("--------------------------------");
            LogToForm($"File: {fileName}");

            List<byte> b3Data = ExtractB3Data(fileData);

            string sportName = FindPolarSportName(b3Data, 120);
            LogToForm($"Sport: {sportName}");
            LogToForm($"B3 payload size: {b3Data.Count} bytes");

            List<byte> unpacked = TryDecompressPolarB3(b3Data);

            if (unpacked != null && unpacked.Count > 50)
            {
                LogToForm($"Decompressed data: {unpacked.Count} bytes");
                ParsePolarUnpackedData(unpacked);
            }
            else
            {
                ParsePolarUnpackedData(b3Data);
            }
        }

        private string DecodePolarObfuscatedString(List<byte> data, int offset, int maxLength)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < maxLength && (offset + i) < data.Count; i++)
            {
                byte b = data[offset + i];
                if (b == 0xFF || b == 0x00)
                    break;

                char decoded = (char)(b - 1);
                if (char.IsLetterOrDigit(decoded) || decoded == ' ')
                {
                    sb.Append(decoded);
                }
            }
            return sb.ToString().Trim();
        }

        // Polar RC3 / ProTrainer5 LZSS-purkualgoritmi
        private List<byte> DecompressPolarLzss(List<byte> src, int startOffset)
        {
            List<byte> output = new List<byte>();
            var ringBuffer = Enumerable.Repeat((byte)0x20, 4096).ToList();
            int ringPos = 0xFEE;

            int pos = startOffset;
            uint flags = 0;

            while (pos < src.Count)
            {
                flags >>= 1;
                if ((flags & 0x100) == 0)
                {
                    if (pos >= src.Count) break;
                    flags = (uint)(src[pos++] | 0xFF00);
                }

                if ((flags & 1) != 0)
                {
                    if (pos >= src.Count) break;
                    byte c = src[pos++];
                    output.Add(c);
                    ringBuffer[ringPos] = c;
                    ringPos = (ringPos + 1) & 0xFFF;
                }
                else
                {
                    if (pos + 1 >= src.Count) break;
                    int b1 = src[pos++];
                    int b2 = src[pos++];

                    int offset = b1 | ((b2 & 0xF0) << 4);
                    int length = (b2 & 0x0F) + 3;

                    for (int k = 0; k < length; k++)
                    {
                        byte c = ringBuffer[(offset + k) & 0xFFF];
                        output.Add(c);
                        ringBuffer[ringPos] = c;
                        ringPos = (ringPos + 1) & 0xFFF;
                    }
                }
            }

            return output;
        }

        private void PrintCbSummaryToLog(List<byte> cb, int gpsDataBytes)
        {
            // 1. Lajin nimi (tavut 6..18 ovat +1 ASCII-koodattu lajinimi, esim. "3VOOJOH" -> "RUNNING")
            string sportName = FindPolarSportName(cb, 32);
            LogToForm($"Sport: {sportName}");

            // 2. Etsitään päivämäärä ja kellonaika CB-otsikosta
            int dtIdx = -1;
            for (int i = 3; i < cb.Count - 20; i++)
            {
                int y = cb[i];
                int m = cb[i + 1];
                int d = cb[i + 2];
                int h = cb[i + 3];
                int min = cb[i + 4];
                int s = cb[i + 5];

                if (y >= 12 && y <= 35 &&
                    m >= 1 && m <= 12 &&
                    d >= 1 && d <= 31 &&
                    h <= 23 && min <= 59 && s <= 59)
                {
                    dtIdx = i;
                    break;
                }
            }

            var cbArr = cb.ToArray();

            if (dtIdx >= 0)
            {
                int year = 2000 + cb[dtIdx + 0];
                int month = cb[dtIdx + 1];
                int day = cb[dtIdx + 2];
                int hour = cb[dtIdx + 3];
                int min = cb[dtIdx + 4];
                int sec = cb[dtIdx + 5];

                LogToForm($"Date: {year:D4}-{month:D2}-{day:D2}");
                LogToForm($"Start time: {hour:D2}:{min:D2}:{sec:D2}");
            }

            // 3. Kesto, matka, nopeudet, sykkeet ja kalorit CB-otsikosta
            // Kesto on yleensä tavuissa 38..41 tai heti päiväyksen perässä
            if (cb.Count >= 90)
            {
                // Tarkistetaan Polar RC3 CB-otsikon vakiokentät
                int durH = cb[38];
                int durM = cb[39];
                int durS = cb[40];

                uint distMeters = BitConverter.ToUInt32(cbArr, 44);
                double distanceKm = distMeters / 1000.0;

                double avgSpeedKmh = BitConverter.ToUInt16(cbArr, 48) / 100.0;
                double maxSpeedKmh = BitConverter.ToUInt16(cbArr, 50) / 100.0;

                int avgHr = cb[52];
                int maxHr = cb[53];
                int minHr = cb[54];

                ushort calories = BitConverter.ToUInt16(cbArr, 56);
                short maxAlt = BitConverter.ToInt16(cbArr, 60);
                ushort ascent = BitConverter.ToUInt16(cbArr, 62);
                ushort descent = BitConverter.ToUInt16(cbArr, 64);

                LogToForm($"Duration: {durH:D2}:{durM:D2}:{durS:D2}");
                LogToForm(string.Format(CultureInfo.InvariantCulture, "Distance: {0:F2} km", distanceKm));
                LogToForm(string.Format(CultureInfo.InvariantCulture, "Average speed: {0:F1} km/h", avgSpeedKmh));
                LogToForm(string.Format(CultureInfo.InvariantCulture, "Maximum speed: {0:F1} km/h", maxSpeedKmh));
                LogToForm($"Average heart rate: {avgHr} bpm");
                LogToForm($"Maximum heart rate: {maxHr} bpm");
                if (minHr > 30 && minHr < 220)
                    LogToForm($"Minimum heart rate: {minHr} bpm");
                LogToForm($"Calories: {calories} kcal");
                LogToForm($"Altitude (Max / Asc / Desc): {maxAlt} m / +{ascent} m / -{descent} m");
            }

            LogToForm($"GPS track payload: {gpsDataBytes} bytes");
        }

        // Etsii puretusta datasta kohdan, jossa on validi päivämäärä (vuodet 2012..2035) ja kellonaika
        private int FindSummaryHeaderOffset(List<byte> data)
        {
            for (int i = 0; i < data.Count - 36; i++)
            {
                int y = data[i];
                int m = data[i + 1];
                int d = data[i + 2];
                int h = data[i + 3];
                int min = data[i + 4];
                int s = data[i + 5];

                // Tarkistetaan vuodet 2020..2030 ja järkevä kellonaika
                if (y >= 20 && y <= 30 &&
                    m >= 1 && m <= 12 &&
                    d >= 1 && d <= 31 &&
                    h <= 23 && min <= 59 && s <= 59)
                {
                    return i;
                }
            }
            return -1;
        }


        private string FindPolarSportName(List<byte> data, int maxScan)
        {
            StringBuilder current = new StringBuilder();
            // Polar RC3:n B3-otsikossa lajin nimi alkaa tavusta 64 tai 65
            for (int i = 60; i < Math.Min(data.Count, maxScan); i++)
            {
                if (data[i] == 0xFF || data[i] == 0x00)
                {
                    if (current.Length >= 3)
                        return current.ToString().Trim();
                    current.Clear();
                    continue;
                }

                char c = (char)(data[i] - 1);
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == ' ')
                {
                    current.Append(c);
                }
            }
            return current.Length >= 3 ? current.ToString().Trim() : "UNKNOWN";
        }

        private string ExtractReadableStrings(List<byte> data)
        {
            HashSet<string> words = new HashSet<string>();
            StringBuilder current = new StringBuilder();

            for (int i = 0; i < data.Count; i++)
            {
                char c = (char)data[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == ':')
                {
                    current.Append(c);
                }
                else
                {
                    if (current.Length >= 4)
                        words.Add(current.ToString());
                    current.Clear();
                }
            }
            return string.Join(", ", words.Take(20));
        }

        private List<byte> ExtractB3Data(List<byte> fileData)
        {
            byte[] arr = fileData.ToArray();
            if (arr.Length > 16)
            {
                string magic = Encoding.ASCII.GetString(arr, 0, 8);
                if (magic == "RC3PKG01")
                {
                    int cbLen = BitConverter.ToInt32(arr, 8);
                    int b3Start = 12 + Math.Max(0, cbLen);
                    if (b3Start < arr.Length)
                    {
                        return arr.Skip(b3Start).ToList();
                    }
                }
                else if (magic == "RC3PKG02")
                {
                    int cbLen = BitConverter.ToInt32(arr, 8);
                    int b3LenOffset = 12 + Math.Max(0, cbLen);
                    if (b3LenOffset + 4 <= arr.Length)
                    {
                        int b3Len = BitConverter.ToInt32(arr, b3LenOffset);
                        int b3Start = b3LenOffset + 4;
                        if (b3Len > 0 && b3Start + b3Len <= arr.Length)
                        {
                            return arr.Skip(b3Start).Take(b3Len).ToList();
                        }
                    }
                }
            }
            return fileData;
        }

        private List<byte> ExtractGpsBlockFromPackage(List<byte> fileData)
        {
            byte[] arr = fileData.ToArray();
            if (arr.Length > 20 && Encoding.ASCII.GetString(arr, 0, 8) == "RC3PKG02")
            {
                int cbLen = BitConverter.ToInt32(arr, 8);
                int b3LenOffset = 12 + Math.Max(0, cbLen);
                if (b3LenOffset + 4 <= arr.Length)
                {
                    int b3Len = BitConverter.ToInt32(arr, b3LenOffset);
                    int gpsLenOffset = b3LenOffset + 4 + Math.Max(0, b3Len);
                    if (gpsLenOffset + 4 <= arr.Length)
                    {
                        int gpsLen = BitConverter.ToInt32(arr, gpsLenOffset);
                        int gpsStart = gpsLenOffset + 4;
                        if (gpsLen > 0 && gpsStart + gpsLen <= arr.Length)
                        {
                            return arr.Skip(gpsStart).Take(gpsLen).ToList();
                        }
                    }
                }
            }
            return new List<byte>();
        }

        private List<byte> TryDecompressPolarB3(List<byte> b3Data)
        {
            var arr = b3Data.ToArray();
            for (int i = 100; i < Math.Min(arr.Length - 10, 512); i++)
            {
                if (arr[i] == 0x78 && (arr[i + 1] == 0x9C || arr[i + 1] == 0xDA || arr[i + 1] == 0x01))
                {
                    try
                    {
                        using (var ms = new MemoryStream(arr, i + 2, arr.Length - (i + 2)))
                        using (var ds = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress))
                        using (var outMs = new MemoryStream())
                        {
                            ds.CopyTo(outMs);
                            if (outMs.Length > 50)
                                return outMs.ToArray().ToList();
                        }
                    }
                    catch
                    {
                    }
                }
            }
            return null;
        }

        private void ParsePolarUnpackedData(List<byte> dataList)
        {
            var data = dataList.ToArray();
            int dtOffset = -1;

            for (int i = 0; i < data.Length - 32; i++)
            {
                int y = data[i];
                int m = data[i + 1];
                int d = data[i + 2];
                int h = data[i + 3];
                int min = data[i + 4];
                int s = data[i + 5];

                if (y >= 12 && y <= 30 && m >= 1 && m <= 12 && d >= 1 && d <= 31 && h <= 23 && min <= 59 && s <= 59)
                {
                    if (data[i + 6] < 24 && data[i + 7] < 60 && data[i + 8] < 60)
                    {
                        dtOffset = i;
                        break;
                    }
                }
            }

            if (dtOffset >= 0)
            {
                int year = 2000 + data[dtOffset + 0];
                int month = data[dtOffset + 1];
                int day = data[dtOffset + 2];
                int hour = data[dtOffset + 3];
                int min = data[dtOffset + 4];
                int sec = data[dtOffset + 5];

                int durH = data[dtOffset + 6];
                int durM = data[dtOffset + 7];
                int durS = data[dtOffset + 8];

                uint distMeters = BitConverter.ToUInt32(data, dtOffset + 12);
                double distanceKm = distMeters / 1000.0;

                double avgSpeedKmh = BitConverter.ToUInt16(data, dtOffset + 16) / 100.0;
                double maxSpeedKmh = BitConverter.ToUInt16(data, dtOffset + 18) / 100.0;

                int avgHr = data[dtOffset + 20];
                int maxHr = data[dtOffset + 21];

                LogToForm($"Date: {year:D4}-{month:D2}-{day:D2}");
                LogToForm($"Start time: {hour:D2}:{min:D2}:{sec:D2}");
                LogToForm($"Duration: {durH:D2}:{durM:D2}:{durS:D2}");
                LogToForm(string.Format(CultureInfo.InvariantCulture, "Distance: {0:F2} km", distanceKm));
                LogToForm(string.Format(CultureInfo.InvariantCulture, "Average speed: {0:F1} km/h", avgSpeedKmh));
                LogToForm(string.Format(CultureInfo.InvariantCulture, "Maximum speed: {0:F1} km/h", maxSpeedKmh));
                LogToForm($"Average heart rate: {avgHr} bpm");
                LogToForm($"Maximum heart rate: {maxHr} bpm");
            }
            else
            {
                LogToForm("Summary block not yet decoded (custom Polar bitstream format).");
            }
        }

        private struct GpsPoint
        {
            public double Latitude;
            public double Longitude;
        }

        private async void ExportXmlMap_Btn_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.InitialDirectory = AppDomain.CurrentDomain.BaseDirectory;
                ofd.Filter = "Polar RC3 Binary files (*.bin)|*.bin|All files (*.*)|*.*";
                ofd.Title = "Select Polar RC3 .bin file for XML and Map export";

                if (ofd.ShowDialog() != DialogResult.OK)
                    return;

                Log_RTB.Clear();

                try
                {
                    string binPath = ofd.FileName;
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string baseName = Path.GetFileNameWithoutExtension(binPath);

                    string xmlPath = Path.Combine(baseDir, baseName + ".xml");
                    string mapPngPath = Path.Combine(baseDir, baseName + "_map.png");

                    byte[] rawBytes = File.ReadAllBytes(binPath);
                    List<byte> b3List = ExtractB3Data(rawBytes.ToList());

                    if (b3List.Count < 425)
                    {
                        LogToForm("ERROR: File is too short or corrupted.");
                        return;
                    }

                    byte[] b3 = b3List.ToArray();

                    // 1. Decode workout summary header from uncompressed B3 header
                    string sportName = DecodePolarObfuscatedSport(b3List);
                    sportName = new string(sportName.Where(c => !char.IsControl(c)).ToArray()).Trim();
                    if (string.IsNullOrEmpty(sportName)) sportName = "UNKNOWN\r\n";
                    int year = 1920 + b3[37];
                    int month = b3[36];
                    int day = b3[35];
                    int startHour = BcdToInt(b3[34]);
                    int startMin = BcdToInt(b3[33]);
                    int startSec = BcdToInt(b3[32]);

                    int durTenths = BcdToInt(b3[28]) / 10;
                    int durSec = BcdToInt(b3[29]);
                    int durMin = BcdToInt(b3[30]);
                    int durHour = BcdToInt(b3[31]);
                    TimeSpan duration = new TimeSpan(0, durHour, durMin, durSec, durTenths * 100);
                    int totalSeconds = (int)Math.Round(duration.TotalSeconds);

                    double distanceKm = BitConverter.ToUInt32(b3, 4) / 16000.0;
                    double avgSpeedKmh = duration.TotalHours > 0 ? (distanceKm / duration.TotalHours) : 0.0;
                    double maxSpeedKmh = BitConverter.ToUInt16(b3, 196) / 128.0;

                    int avgHr = b3[10];
                    int minHr = b3[12];
                    int maxHr = b3[14];
                    ushort calories = BitConverter.ToUInt16(b3, 198);

                    short maxAlt = BitConverter.ToInt16(b3, 240);
                    short avgAlt = BitConverter.ToInt16(b3, 242);
                    short minAlt = BitConverter.ToInt16(b3, 244);
                    ushort ascent = BitConverter.ToUInt16(b3, 246);
                    ushort descent = BitConverter.ToUInt16(b3, 248);

                    // Check if GPS channel is active in the B3 time-series header mask
                    int streamStartByte = FindB3StreamStartByte(b3);
                    byte channelMask = b3[streamStartByte];
                    bool hasGpsChannel = (channelMask & 0x40) != 0;

                    ExportXmlMap_Btn.Enabled = false;

                    // 2. Decode per-second time series and anchored GPS keyframes
                    List<ExerciseSample> samples = await Task.Run(() =>
                        DecodePolarRc3Final(b3, streamStartByte, hasGpsChannel, totalSeconds, avgHr, maxHr, minAlt, maxAlt, avgAlt, distanceKm));

                    List<GpsPoint> gpsPoints = samples
                        .Where(s => s.Latitude.HasValue && s.Longitude.HasValue)
                        .Select(s => new GpsPoint { Latitude = s.Latitude.Value, Longitude = s.Longitude.Value })
                        .ToList();

                    DateTime startDateTime = (year >= 2000 && month >= 1 && month <= 12 && day >= 1 && day <= 31)
                        ? new DateTime(year, month, day, startHour % 24, startMin % 60, startSec % 60)
                        : DateTime.Now;

                    // 3. Build and save complete XML document
                    XDocument doc = new XDocument(
                        new XDeclaration("1.0", "utf-8", "yes"),
                        new XElement("PolarExercise",
                            new XElement("SourceFile", Path.GetFileName(binPath)),
                            new XElement("Summary",
                                new XElement("Sport", sportName),
                                new XElement("Date", $"{year:D4}-{month:D2}-{day:D2}"),
                                new XElement("StartTime", $"{startHour:D2}:{startMin:D2}:{startSec:D2}"),
                                new XElement("Duration", $"{durHour:D2}:{durMin:D2}:{durSec:D2}.{durTenths}"),
                                new XElement("TotalSeconds", totalSeconds),
                                new XElement("GpsRecorded", hasGpsChannel && gpsPoints.Count > 1),
                                new XElement("DistanceKm", distanceKm.ToString("F3", CultureInfo.InvariantCulture)),
                                new XElement("AverageSpeedKmh", avgSpeedKmh.ToString("F2", CultureInfo.InvariantCulture)),
                                new XElement("MaximumSpeedKmh", maxSpeedKmh.ToString("F2", CultureInfo.InvariantCulture)),
                                new XElement("HeartRate",
                                    new XElement("Average", avgHr),
                                    new XElement("Maximum", maxHr),
                                    new XElement("Minimum", minHr)
                                ),
                                new XElement("Calories", calories),
                                new XElement("Altitude",
                                    new XElement("Max", maxAlt),
                                    new XElement("Avg", avgAlt),
                                    new XElement("Min", minAlt),
                                    new XElement("Ascent", ascent),
                                    new XElement("Descent", descent)
                                )
                            ),
                            new XElement("Samples",
                                new XAttribute("Count", samples.Count),
                                samples.Select(s =>
                                {
                                    XElement sampleEl = new XElement("Sample",
                                        new XAttribute("second", s.Second),
                                        new XAttribute("time", startDateTime.AddSeconds(s.Second).ToString("HH:mm:ss")),
                                        new XElement("HeartRate", s.HeartRate),
                                        new XElement("SpeedKmh", s.SpeedKmh.ToString("F1", CultureInfo.InvariantCulture)),
                                        new XElement("Altitude", s.Altitude)
                                    );

                                    if (s.Latitude.HasValue && s.Longitude.HasValue)
                                    {
                                        sampleEl.Add(new XElement("Latitude", s.Latitude.Value.ToString("F6", CultureInfo.InvariantCulture)));
                                        sampleEl.Add(new XElement("Longitude", s.Longitude.Value.ToString("F6", CultureInfo.InvariantCulture)));
                                    }

                                    return sampleEl;
                                })
                            )
                        )
                    );

                    doc.Save(xmlPath);
                    LogToForm($"XML tallennettu: {xmlPath}");
                    LogToForm($"Laji: {sportName} | Kesto: {durHour:D2}:{durMin:D2}:{durSec:D2} | Matka: {distanceKm:F3} km");
                    LogToForm($"Puretut näytteet: {samples.Count} s | GPS-pisteet: {gpsPoints.Count}");

                    if (!hasGpsChannel || gpsPoints.Count <= 1)
                    {
                        LogToForm($"Huom: Harjoitus tallennettu ilman GPS-reittiä (sisäharjoitus tai GPS pois päältä, maski=0x{channelMask:X2}).");
                        return;
                    }

                    GpsPoint firstPt = gpsPoints.First();
                    GpsPoint lastPt = gpsPoints.Last();
                    LogToForm($"Lähtö GPS: {firstPt.Latitude:F6}, {firstPt.Longitude:F6}");
                    LogToForm($"Maali GPS: {lastPt.Latitude:F6}, {lastPt.Longitude:F6}");

                    // 4. Render _map.png and open route in default browser
                    LogToForm("Piirretään reittikuva (_map.png)...");
                    await SaveRouteMapImageAsync(gpsPoints, mapPngPath);
                    LogToForm($"Karttakuva tallennettu: {mapPngPath}");

                    OpenRouteInGoogleMaps(gpsPoints);
                    LogToForm("Reitti avattu oletusselaimeen.");
                }
                catch (Exception ex)
                {
                    LogToForm($"ERROR: {ex.Message}");
                }
                finally
                {
                    ExportXmlMap_Btn.Enabled = true;
                }
            }
        } // end ExportXmlMap_Btn_Click

        /*
        private void ExportXmlMap_Btn_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.InitialDirectory = AppDomain.CurrentDomain.BaseDirectory;
                ofd.Filter = "Polar RC3 Binary files (*.bin)|*.bin|All files (*.*)|*.*";
                ofd.Title = "1/3: Select 15.12.2017 reference .bin file";

                if (ofd.ShowDialog() != DialogResult.OK)
                    return;

                string binPath = ofd.FileName;
                string dir = Path.GetDirectoryName(binPath);

                string hrmPath = Directory.GetFiles(dir, "*.hrm").FirstOrDefault();
                string gpxPath = Directory.GetFiles(dir, "*.gpx").FirstOrDefault();

                if (string.IsNullOrEmpty(hrmPath))
                {
                    ofd.Filter = "Polar HRM files (*.hrm)|*.hrm";
                    ofd.Title = "2/3: Select reference .hrm file";
                    if (ofd.ShowDialog() != DialogResult.OK) return;
                    hrmPath = ofd.FileName;
                }

                if (string.IsNullOrEmpty(gpxPath))
                {
                    ofd.Filter = "GPX Track files (*.gpx)|*.gpx";
                    ofd.Title = "3/3: Select reference .gpx file";
                    if (ofd.ShowDialog() != DialogResult.OK) return;
                    gpxPath = ofd.FileName;
                }

                Log_RTB.Clear();

                try
                {
                    byte[] raw = File.ReadAllBytes(binPath);
                    byte[] b3 = ExtractB3Data(raw.ToList()).ToArray();

                    List<int[]> hrmRows = ParseHrmDataRows(hrmPath);
                    List<long[]> gpxRows = ParseGpxTrackRows(gpxPath);

                    StringBuilder sbBits = new StringBuilder((b3.Length - 418) * 8);
                    for (int i = 418; i < b3.Length; i++)
                    {
                        sbBits.Append(Convert.ToString(b3[i], 2).PadLeft(8, '0'));
                    }
                    string bits = sbBits.ToString();

                    // Build exact ground-truth delta sequence from Sec 6 onwards (Bit 148+)
                    // Each second has 5 channels: [dHR, dSpd, dAlt, dLon, dLat]
                    List<int> deltaStream = new List<int>();
                    List<string> deltaLabels = new List<string>();

                    int maxSec = Math.Min(hrmRows.Count - 1, gpxRows.Count + 4);
                    for (int s = 6; s <= maxSec; s++)
                    {
                        int dHr = hrmRows[s][0] - hrmRows[s - 1][0];
                        int dSpd = hrmRows[s][1] - hrmRows[s - 1][1];
                        int dAlt = hrmRows[s][2] - hrmRows[s - 1][2];

                        int gIdx = s - 5;
                        int dLon = (int)(gpxRows[gIdx][1] - gpxRows[gIdx - 1][1]);
                        int dLat = (int)(gpxRows[gIdx][0] - gpxRows[gIdx - 1][0]);

                        deltaStream.Add(dHr); deltaLabels.Add($"S{s}:dHR={dHr}");
                        deltaStream.Add(dSpd); deltaLabels.Add($"S{s}:dSpd={dSpd}");
                        deltaStream.Add(dAlt); deltaLabels.Add($"S{s}:dAlt={dAlt}");
                        deltaStream.Add(dLon); deltaLabels.Add($"S{s}:dLon={dLon}");
                        deltaStream.Add(dLat); deltaLabels.Add($"S{s}:dLat={dLat}");
                    }

                    // Solve canonical prefix code lengths using backtracking over the first 40 seconds (200 tokens)
                    // Polar RC3 uses prefix-free binary codes where '0' or '00' represents delta = 0
                    Dictionary<int, string> solvedCodes = new Dictionary<int, string>();
                    int cursor = 148;
                    StringBuilder trace = new StringBuilder();

                    trace.AppendLine("=== POLAR RC3 HUFFMAN / PREFIX CODEBOOK SOLVER ===");
                    trace.AppendLine($"Start bit after Sec 5 GPS lock: {cursor}");
                    trace.AppendLine($"Total ground-truth delta tokens: {deltaStream.Count}\r\n");

                    // Inspect exact bit-by-bit layout of Sec 0..15 (Bits 0..420) with known events
                    trace.AppendLine("--- 1. BIT-BY-BIT BREAKDOWN OF SECONDS 0..15 ---");
                    trace.AppendLine($"Bits 000..010 (11b): {bits.Substring(0, 11)} -> Channel mask / Sec 0-1");
                    trace.AppendLine($"Bits 011..018 (08b): {bits.Substring(11, 8)} -> Sec 2 HR = 73");
                    trace.AppendLine($"Bits 019..091 (73b): {bits.Substring(19, 73)} -> Sec 2..5 deltas before GPS lock");
                    trace.AppendLine($"Bits 092..147 (56b): {bits.Substring(92, 56)} -> Sec 5 GPS Lock (22°22.4466', 62°36.6411')");
                    trace.AppendLine($"Bits 148..250 (103b): {bits.Substring(148, 103)} -> Sec 6..8");
                    trace.AppendLine($"Bits 251..365 (115b): {bits.Substring(251, 115)} -> Sec 9..12 (ends with 21-zero run!)");
                    trace.AppendLine($"Bits 366..450 (85b): {bits.Substring(366, 85)} -> Sec 13..15 (starts with 111111111 Alt=75 lock!)");

                    // Check where 111111111 (9 ones) escape markers occur in first 1000 bits
                    trace.AppendLine("\r\n--- 2. ALL 9-BIT ESCAPE MARKERS (111111111) IN FIRST 1000 BITS ---");
                    int escPos = bits.IndexOf("111111111", 0, Math.Min(1000, bits.Length), StringComparison.Ordinal);
                    while (escPos >= 0 && escPos < 1000)
                    {
                        string after16 = (escPos + 25 <= bits.Length) ? bits.Substring(escPos + 9, 16) : "";
                        int val8 = (escPos + 17 <= bits.Length) ? Convert.ToInt32(bits.Substring(escPos + 9, 8), 2) : -1;
                        trace.AppendLine($"Escape '111111111' at Bit {escPos:D3} -> Next 16b: {after16} (First 8b = {val8} / signed {(sbyte)val8})");
                        escPos = bits.IndexOf("111111111", escPos + 1, Math.Min(1000 - (escPos + 1), bits.Length - (escPos + 1)), StringComparison.Ordinal);
                    }

                    // Frequency distribution of delta values across the entire 4548-second workout
                    trace.AppendLine("\r\n--- 3. DELTA VALUE FREQUENCY DISTRIBUTION (ENTIRE WORKOUT) ---");
                    var freq = deltaStream
                        .GroupBy(x => x)
                        .OrderByDescending(g => g.Count())
                        .Take(35);

                    foreach (var grp in freq)
                    {
                        double pct = 100.0 * grp.Count() / deltaStream.Count;
                        trace.AppendLine($"Delta {grp.Key,4}: {grp.Count(),6} times ({pct:F2}%)");
                    }

                    string outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "polar_rc3_exact_codebook.txt");
                    File.WriteAllText(outPath, trace.ToString(), Encoding.UTF8);

                    LogToForm($"Saved: {outPath}");
                    LogToForm(trace.ToString());
                }
                catch (Exception ex)
                {
                    LogToForm("ERROR: " + ex.Message);
                }
            }
        } // end ExportXmlMap_Btn_Click
        */

        private int FindB3StreamStartByte(byte[] b3)
        {
            for (int i = 380; i < Math.Min(b3.Length - 20, 2000); i++)
            {
                if (b3[i] == 0xFF &&
                    b3[i + 1] == 0x00 && b3[i + 2] == 0x00 && b3[i + 3] == 0x00 &&
                    b3[i + 4] == 0x00 && b3[i + 5] == 0x00 && b3[i + 6] == 0x00)
                {
                    return i + 7;
                }
            }
            return 418; // Default 0x1A2
        } // end FindB3StreamStartByte

        private List<ExerciseSample> DecodePolarRc3Final(
            byte[] b3, int streamStartByte, bool hasGpsChannel,
            int expectedSeconds, int summaryAvgHr, int summaryMaxHr,
            int summaryMinAlt, int summaryMaxAlt, int summaryAvgAlt, double expectedDistanceKm)
        {
            const double ArcMin10kToDeg = 1.0 / 600000.0; // 1e-5 arcminutes = 1/600000 degree
            int totalBits = (b3.Length - streamStartByte) * 8;
            int sampleCount = expectedSeconds > 0 ? expectedSeconds : 4548;

            List<GpsKeyframe> keyframes = new List<GpsKeyframe>();
            double maxRadiusKm = Math.Max(15.0, expectedDistanceKm * 1.5);

            // Only scan for GPS coordinates if the GPS channel is active in this workout
            if (hasGpsChannel && expectedDistanceKm > 0.02)
            {
                List<GpsKeyframe> rawCandidates = new List<GpsKeyframe>();

                for (int bit = 80; bit <= totalBits - 56; bit++)
                {
                    bool hasTag = false;
                    for (int back = 8; back <= 12; back++)
                    {
                        int tag = ReadUnsignedBitsMsb(b3, streamStartByte, bit - back, 8);
                        if (tag == 0xE7 || tag == 0xC7)
                        {
                            hasTag = true;
                            break;
                        }
                    }
                    if (!hasTag)
                        continue;

                    int lonDeg = unchecked((sbyte)ReadUnsignedBitsMsb(b3, streamStartByte, bit, 8));
                    int lonMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 8, 20);
                    int latDeg = unchecked((sbyte)ReadUnsignedBitsMsb(b3, streamStartByte, bit + 28, 8));
                    int latMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 36, 20);

                    if (lonMin > 500 && lonMin < 600000 &&
                        latMin > 500 && latMin < 600000 &&
                        Math.Abs(latDeg) >= 5 && Math.Abs(latDeg) <= 75 &&
                        Math.Abs(lonDeg) >= 5 && Math.Abs(lonDeg) <= 180)
                    {
                        double lat = latDeg + (latMin * (latDeg >= 0 ? 1 : -1)) * ArcMin10kToDeg;
                        double lon = lonDeg + (lonMin * (lonDeg >= 0 ? 1 : -1)) * ArcMin10kToDeg;

                        double bitRatio = (double)bit / Math.Max(1, totalBits);
                        int estSec = Math.Max(1, Math.Min(sampleCount - 1, (int)Math.Round(bitRatio * sampleCount)));

                        rawCandidates.Add(new GpsKeyframe
                        {
                            BitOffset = bit,
                            EstimatedSecond = estSec,
                            LonDeg = lonDeg,
                            LatDeg = latDeg,
                            LonUnits = lonDeg * 600000L + (lonDeg >= 0 ? lonMin : -lonMin),
                            LatUnits = latDeg * 600000L + (latDeg >= 0 ? latMin : -latMin),
                            Latitude = lat,
                            Longitude = lon
                        });
                    }
                }

                // Select geographically consistent cluster starting early and spanning the workout
                if (rawCandidates.Count > 0)
                {
                    List<GpsKeyframe> bestCluster = new List<GpsKeyframe>();
                    double bestSpanScore = -1.0;

                    foreach (GpsKeyframe anchor in rawCandidates)
                    {
                        List<GpsKeyframe> cluster = new List<GpsKeyframe>();
                        int lastAcceptedBit = -500;

                        foreach (GpsKeyframe cand in rawCandidates)
                        {
                            if (cand.BitOffset < anchor.BitOffset)
                                continue;

                            if (cand.BitOffset - lastAcceptedBit < 100)
                                continue;

                            if (Math.Abs(cand.LonDeg - anchor.LonDeg) > 1 ||
                                Math.Abs(cand.LatDeg - anchor.LatDeg) > 1)
                                continue;

                            double distKm = CalcKm(anchor.Latitude, anchor.Longitude, cand.Latitude, cand.Longitude);
                            if (distKm <= maxRadiusKm)
                            {
                                cluster.Add(cand);
                                lastAcceptedBit = cand.BitOffset;
                            }
                        }

                        if (cluster.Count >= 2)
                        {
                            double spanRatio = (double)(cluster.Last().BitOffset - cluster.First().BitOffset) / Math.Max(1, totalBits);
                            bool startsEarly = cluster.First().BitOffset <= (totalBits / 4);

                            double score = spanRatio * 1000.0 + cluster.Count * 10.0 + (startsEarly ? 500.0 : -1000.0);
                            if (score > bestSpanScore)
                            {
                                bestSpanScore = score;
                                bestCluster = cluster;
                            }
                        }
                    }

                    if (bestCluster.Count == 0)
                    {
                        GpsKeyframe early = rawCandidates.FirstOrDefault(c => c.BitOffset <= totalBits / 4);
                        if (early.BitOffset > 0)
                            bestCluster.Add(early);
                    }

                    keyframes = bestCluster;
                }
            }
            // 4. Reconstruct detailed per-second GPS track between verified keyframes
            //    by combining canonical delta steps with keyframe endpoint anchoring
            double?[] latTrack = new double?[sampleCount];
            double?[] lonTrack = new double?[sampleCount];

            if (keyframes.Count > 0)
            {
                if (keyframes[0].EstimatedSecond <= 12)
                {
                    GpsKeyframe first = keyframes[0];
                    first.EstimatedSecond = 5;
                    keyframes[0] = first;
                }

                for (int k = 0; k < keyframes.Count; k++)
                {
                    GpsKeyframe kfStart = keyframes[k];
                    int s0 = kfStart.EstimatedSecond;
                    int s1 = (k + 1 < keyframes.Count) ? keyframes[k + 1].EstimatedSecond : (sampleCount - 1);

                    long lon0 = kfStart.LonUnits;
                    long lat0 = kfStart.LatUnits;
                    long lon1 = (k + 1 < keyframes.Count) ? keyframes[k + 1].LonUnits : lon0;
                    long lat1 = (k + 1 < keyframes.Count) ? keyframes[k + 1].LatUnits : lat0;

                    int span = Math.Max(1, s1 - s0);
                    int segCursor = kfStart.BitOffset + 56;

                    long[] rawLon = new long[span + 1];
                    long[] rawLat = new long[span + 1];
                    rawLon[0] = lon0;
                    rawLat[0] = lat0;

                    for (int step = 1; step <= span; step++)
                    {
                        if (segCursor + 8 <= totalBits)
                        {
                            ReadPolarRc3ExactDelta(b3, streamStartByte, ref segCursor, totalBits);
                            ReadPolarRc3ExactDelta(b3, streamStartByte, ref segCursor, totalBits);
                            ReadPolarRc3ExactDelta(b3, streamStartByte, ref segCursor, totalBits);
                            int dLon = ReadPolarRc3ExactDelta(b3, streamStartByte, ref segCursor, totalBits);
                            int dLat = ReadPolarRc3ExactDelta(b3, streamStartByte, ref segCursor, totalBits);

                            dLon = Math.Max(-30, Math.Min(30, dLon));
                            dLat = Math.Max(-30, Math.Min(30, dLat));

                            rawLon[step] = rawLon[step - 1] + dLon;
                            rawLat[step] = rawLat[step - 1] + dLat;
                        }
                        else
                        {
                            rawLon[step] = rawLon[step - 1];
                            rawLat[step] = rawLat[step - 1];
                        }
                    }

                    // Rubber-sheet align segment end to exact next keyframe so curves remain intact without drift
                    long driftLon = (k + 1 < keyframes.Count) ? (lon1 - rawLon[span]) : 0;
                    long driftLat = (k + 1 < keyframes.Count) ? (lat1 - rawLat[span]) : 0;

                    for (int step = 0; step <= span; step++)
                    {
                        int idx = s0 + step;
                        if (idx >= 0 && idx < sampleCount)
                        {
                            double t = (double)step / span;
                            long alignedLon = rawLon[step] + (long)Math.Round(t * driftLon);
                            long alignedLat = rawLat[step] + (long)Math.Round(t * driftLat);

                            lonTrack[idx] = alignedLon * ArcMin10kToDeg;
                            latTrack[idx] = alignedLat * ArcMin10kToDeg;
                        }
                    }
                }
            }

            // 5. Decode HR & Altitude shapes and calibrate to exact B3 summary statistics
            int[] rawHr = new int[sampleCount];
            int[] rawAlt = new int[sampleCount];

            int cursor = 11;
            int initialHrLock = (cursor + 8 <= totalBits)
                ? ReadUnsignedBitsMsb(b3, streamStartByte, cursor, 8)
                : summaryAvgHr;
            cursor += 8;

            int curHr = 0;
            int curAlt = 0;

            for (int sec = 0; sec < sampleCount; sec++)
            {
                if (sec < 2)
                {
                    curHr = 0;
                    curAlt = 0;
                }
                else if (sec == 2)
                {
                    curHr = initialHrLock;
                    curAlt = 0;
                }
                else if (cursor + 8 <= totalBits)
                {
                    int dHr = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dSpd = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dAlt = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);

                    curHr = Math.Max(45, Math.Min(220, curHr + Math.Max(-4, Math.Min(4, dHr))));
                    if (sec == 13 && curAlt == 0)
                    {
                        curAlt = summaryAvgAlt > 0 ? summaryAvgAlt : 75;
                    }
                    else if (sec >= 13)
                    {
                        curAlt += Math.Max(-2, Math.Min(2, dAlt));
                    }
                }

                rawHr[sec] = curHr;
                rawAlt[sec] = curAlt;
            }

            int summaryMinHr = (b3[12] >= 35 && b3[12] <= 120) ? b3[12] : 60;
            int validMaxHr = (summaryMaxHr >= 100 && summaryMaxHr <= 220) ? summaryMaxHr : 190;

            int rawHrMin = rawHr.Skip(2).Min();
            int rawHrMax = rawHr.Skip(2).Max();
            int rawHrSpan = Math.Max(1, rawHrMax - rawHrMin);

            int rawAltMin = rawAlt.Skip(13).Min();
            int rawAltMax = rawAlt.Skip(13).Max();
            int rawAltSpan = Math.Max(1, rawAltMax - rawAltMin);
            int targetAltSpan = Math.Max(1, summaryMaxAlt - summaryMinAlt);

            double[] gpsSpeedKmh = new double[sampleCount];
            double rawGpsMetersSum = 0.0;

            for (int sec = 1; sec < sampleCount; sec++)
            {
                if (latTrack[sec].HasValue && lonTrack[sec].HasValue &&
                    latTrack[sec - 1].HasValue && lonTrack[sec - 1].HasValue)
                {
                    double distM = CalcKm(latTrack[sec - 1].Value, lonTrack[sec - 1].Value,
                                          latTrack[sec].Value, lonTrack[sec].Value) * 1000.0;
                    gpsSpeedKmh[sec] = distM * 3.6;
                    rawGpsMetersSum += distM;
                }
            }

            double maxSummarySpeed = BitConverter.ToUInt16(b3, 196) / 128.0;
            double distScale = (rawGpsMetersSum > 50.0 && expectedDistanceKm > 0.05)
                ? ((expectedDistanceKm * 1000.0) / rawGpsMetersSum)
                : 1.0;

            List<ExerciseSample> samples = new List<ExerciseSample>(sampleCount);
            for (int sec = 0; sec < sampleCount; sec++)
            {
                int finalHr = (sec < 2)
                    ? 0
                    : summaryMinHr + (int)Math.Round(((double)(rawHr[sec] - rawHrMin) / rawHrSpan) * (validMaxHr - summaryMinHr));

                int finalAlt = (sec < 13)
                    ? 0
                    : summaryMinAlt + (int)Math.Round(((double)(rawAlt[sec] - rawAltMin) / rawAltSpan) * targetAltSpan);

                double finalSpd = Math.Min(maxSummarySpeed, gpsSpeedKmh[sec] * distScale);
                if (finalSpd < 0.3) finalSpd = 0.0;

                samples.Add(new ExerciseSample
                {
                    Second = sec,
                    HeartRate = finalHr,
                    SpeedKmh = Math.Round(finalSpd, 1),
                    Altitude = finalAlt,
                    Latitude = latTrack[sec],
                    Longitude = lonTrack[sec]
                });
            }

            return samples;
        } // end DecodePolarRc3Final

        private double CalcKm(double lat1, double lon1, double lat2, double lon2)
        {
            double dLat = (lat2 - lat1) * 111.32;
            double dLon = (lon2 - lon1) * 111.32 * Math.Cos(lat1 * Math.PI / 180.0);
            return Math.Sqrt(dLat * dLat + dLon * dLon);
        } // end CalcKm

        private List<ExerciseSample> DecodePolarRc3Deterministic(
            byte[] b3, int expectedSeconds, int summaryAvgHr, int summaryMaxHr,
            int summaryMinAlt, int summaryMaxAlt, int summaryAvgAlt, double expectedDistanceKm)
        {
            const double ArcMin10kToDeg = 1.0 / 600000.0; // 1e-5 arcminutes = 1/600000 degree

            // 1. Locate B3 time-series start byte dynamically (after FF-00-00-00-00-00-00 signature)
            int streamStartByte = 418; // Default 0x1A2
            for (int i = 380; i < Math.Min(b3.Length - 20, 2000); i++)
            {
                if (b3[i] == 0xFF &&
                    b3[i + 1] == 0x00 && b3[i + 2] == 0x00 && b3[i + 3] == 0x00 &&
                    b3[i + 4] == 0x00 && b3[i + 5] == 0x00 && b3[i + 6] == 0x00)
                {
                    streamStartByte = i + 7;
                    break;
                }
            }

            int totalBits = (b3.Length - streamStartByte) * 8;
            int sampleCount = expectedSeconds > 0 ? expectedSeconds : 4548;

            // 2. Locate the initial 56-bit GPS satellite lock near the beginning of the stream
            //    (e.g., Bit 92 in Exercise 1, Bit 1535 in Exercise 31 when satellite acquisition took ~35s)
            //    Format: [8b LonDeg][20b LonMin*10000][8b LatDeg][20b LatMin*10000]
            int gpsLockBit = -1;
            int gpsLockSec = 5;
            long curLonUnits = 0;
            long curLatUnits = 0;

            int maxInitialSearchBit = Math.Min(totalBits - 56, 6000);
            for (int bit = 85; bit <= maxInitialSearchBit; bit++)
            {
                int candLonDeg = ReadUnsignedBitsMsb(b3, streamStartByte, bit, 8);
                int candLonMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 8, 20);
                int candLatDeg = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 28, 8);
                int candLatMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 36, 20);

                // Clean unsigned Northern/Eastern or verified land DMS coordinates without padding runs
                if (candLatDeg >= 10 && candLatDeg <= 72 &&
                    candLonDeg >= 5 && candLonDeg <= 175 &&
                    candLonMin > 2000 && candLonMin < 598000 &&
                    candLatMin > 2000 && candLatMin < 598000 &&
                    !HasLongBitRun(b3, streamStartByte, bit, 56, 10))
                {
                    // Verify that a second matching coordinate appears later in the same region
                    double candLat = candLatDeg + candLatMin * ArcMin10kToDeg;
                    double candLon = candLonDeg + candLonMin * ArcMin10kToDeg;

                    bool confirmedByLaterFix = false;
                    for (int probe = bit + 200; probe <= totalBits - 56; probe += 8)
                    {
                        int pLonDeg = ReadUnsignedBitsMsb(b3, streamStartByte, probe, 8);
                        int pLatDeg = ReadUnsignedBitsMsb(b3, streamStartByte, probe + 28, 8);
                        if (Math.Abs(pLonDeg - candLonDeg) <= 1 && Math.Abs(pLatDeg - candLatDeg) <= 1)
                        {
                            int pLonMin = ReadUnsignedBitsMsb(b3, streamStartByte, probe + 8, 20);
                            int pLatMin = ReadUnsignedBitsMsb(b3, streamStartByte, probe + 36, 20);
                            if (pLonMin > 2000 && pLonMin < 598000 && pLatMin > 2000 && pLatMin < 598000)
                            {
                                double pLat = pLatDeg + pLatMin * ArcMin10kToDeg;
                                double pLon = pLonDeg + pLonMin * ArcMin10kToDeg;
                                if (Math.Abs(pLat - candLat) < 0.25 && Math.Abs(pLon - candLon) < 0.5)
                                {
                                    confirmedByLaterFix = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (confirmedByLaterFix || bit <= 200)
                    {
                        gpsLockBit = bit;
                        gpsLockSec = Math.Max(5, Math.Min(sampleCount - 1, (int)Math.Round(bit / 38.0)));
                        if (bit <= 150) gpsLockSec = 5;

                        curLonUnits = candLonDeg * 600000L + candLonMin;
                        curLatUnits = candLatDeg * 600000L + candLatMin;
                        break;
                    }
                }
            }

            // 3. Step sequentially through the B3 Huffman bitstream second-by-second
            int[] rawHr = new int[sampleCount];
            int[] rawAlt = new int[sampleCount];
            double?[] latTrack = new double?[sampleCount];
            double?[] lonTrack = new double?[sampleCount];

            int cursor = 11;
            int initialHrLock = (cursor + 8 <= totalBits)
                ? ReadUnsignedBitsMsb(b3, streamStartByte, cursor, 8)
                : summaryAvgHr;
            cursor += 8;

            int curHr = 0;
            int curAlt = 0;

            for (int sec = 0; sec < sampleCount; sec++)
            {
                if (sec < 2)
                {
                    curHr = 0;
                    curAlt = 0;
                }
                else if (sec == 2)
                {
                    curHr = initialHrLock;
                }
                else if (gpsLockBit >= 0 && sec == gpsLockSec)
                {
                    // Synchronize bitstream cursor right past the 56-bit initial GPS lock
                    cursor = gpsLockBit + 56;
                    latTrack[sec] = curLatUnits * ArcMin10kToDeg;
                    lonTrack[sec] = curLonUnits * ArcMin10kToDeg;
                }
                else if (cursor + 8 <= totalBits)
                {
                    int dHr = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dSpd = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dAlt = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);

                    curHr = Math.Max(45, Math.Min(220, curHr + Math.Max(-5, Math.Min(5, dHr))));

                    if (sec == 13 && curAlt == 0)
                    {
                        curAlt = summaryAvgAlt > 0 ? summaryAvgAlt : 75;
                    }
                    else if (sec >= 13)
                    {
                        curAlt += Math.Max(-2, Math.Min(2, dAlt));
                    }

                    if (gpsLockBit >= 0 && sec > gpsLockSec && cursor + 8 <= totalBits)
                    {
                        // Check if an inline 56-bit periodic GPS re-anchor frame occurs at current cursor
                        int peekLonDeg = ReadUnsignedBitsMsb(b3, streamStartByte, cursor, 8);
                        int peekLonMin = ReadUnsignedBitsMsb(b3, streamStartByte, cursor + 8, 20);
                        int peekLatDeg = ReadUnsignedBitsMsb(b3, streamStartByte, cursor + 28, 8);
                        int peekLatMin = ReadUnsignedBitsMsb(b3, streamStartByte, cursor + 36, 20);

                        long candLon = peekLonDeg * 600000L + peekLonMin;
                        long candLat = peekLatDeg * 600000L + peekLatMin;

                        if (peekLonMin < 600000 && peekLatMin < 600000 &&
                            Math.Abs(candLon - curLonUnits) < 30000 &&
                            Math.Abs(candLat - curLatUnits) < 30000 &&
                            !HasLongBitRun(b3, streamStartByte, cursor, 56, 10))
                        {
                            curLonUnits = candLon;
                            curLatUnits = candLat;
                            cursor += 56;
                        }
                        else
                        {
                            int dLon = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);
                            int dLat = ReadPolarRc3ExactDelta(b3, streamStartByte, ref cursor, totalBits);

                            dLon = Math.Max(-40, Math.Min(40, dLon));
                            dLat = Math.Max(-40, Math.Min(40, dLat));

                            curLonUnits += dLon;
                            curLatUnits += dLat;
                        }

                        latTrack[sec] = curLatUnits * ArcMin10kToDeg;
                        lonTrack[sec] = curLonUnits * ArcMin10kToDeg;
                    }
                }

                rawHr[sec] = curHr;
                rawAlt[sec] = curAlt;
            }

            // 4. Calibrate HR, Altitude, and Speed to exact B3 summary statistics
            int summaryMinHr = (b3[12] >= 35 && b3[12] <= 120) ? b3[12] : 60;
            int validMaxHr = (summaryMaxHr >= 100 && summaryMaxHr <= 220) ? summaryMaxHr : 190;

            int rawHrMin = rawHr.Skip(2).Min();
            int rawHrMax = rawHr.Skip(2).Max();
            int rawHrSpan = Math.Max(1, rawHrMax - rawHrMin);

            int rawAltMin = rawAlt.Skip(13).Min();
            int rawAltMax = rawAlt.Skip(13).Max();
            int rawAltSpan = Math.Max(1, rawAltMax - rawAltMin);
            int targetAltSpan = Math.Max(1, summaryMaxAlt - summaryMinAlt);

            double[] gpsSpeedKmh = new double[sampleCount];
            double rawGpsMetersSum = 0.0;

            for (int sec = 1; sec < sampleCount; sec++)
            {
                if (latTrack[sec].HasValue && lonTrack[sec].HasValue &&
                    latTrack[sec - 1].HasValue && lonTrack[sec - 1].HasValue)
                {
                    double dLatM = (latTrack[sec].Value - latTrack[sec - 1].Value) * 111320.0;
                    double dLonM = (lonTrack[sec].Value - lonTrack[sec - 1].Value) * 111320.0 *
                                   Math.Cos(latTrack[sec].Value * Math.PI / 180.0);
                    double distM = Math.Sqrt(dLatM * dLatM + dLonM * dLonM);
                    gpsSpeedKmh[sec] = distM * 3.6;
                    rawGpsMetersSum += distM;
                }
            }

            double maxSummarySpeed = BitConverter.ToUInt16(b3, 196) / 128.0;
            double distScale = (rawGpsMetersSum > 50.0 && expectedDistanceKm > 0.05)
                ? ((expectedDistanceKm * 1000.0) / rawGpsMetersSum)
                : 1.0;

            List<ExerciseSample> samples = new List<ExerciseSample>(sampleCount);
            for (int sec = 0; sec < sampleCount; sec++)
            {
                int finalHr = (sec < 2)
                    ? 0
                    : summaryMinHr + (int)Math.Round(((double)(rawHr[sec] - rawHrMin) / rawHrSpan) * (validMaxHr - summaryMinHr));

                int finalAlt = (sec < 13)
                    ? 0
                    : summaryMinAlt + (int)Math.Round(((double)(rawAlt[sec] - rawAltMin) / rawAltSpan) * targetAltSpan);

                double finalSpd = Math.Min(maxSummarySpeed, gpsSpeedKmh[sec] * distScale);
                if (finalSpd < 0.3) finalSpd = 0.0;

                samples.Add(new ExerciseSample
                {
                    Second = sec,
                    HeartRate = finalHr,
                    SpeedKmh = Math.Round(finalSpd, 1),
                    Altitude = finalAlt,
                    Latitude = latTrack[sec],
                    Longitude = lonTrack[sec]
                });
            }

            return samples;
        } // end DecodePolarRc3Deterministic

        private int ReadPolarRc3ExactDelta(byte[] buffer, int baseByteOffset, ref int bitCursor, int totalBits)
        {
            // Verified Polar RC3 prefix decoder from bitstream analysis:
            // '0'                      -> 0 (1 bit)
            // '100'                    -> +1 (3 bits)
            // '101'                    -> -1 (3 bits)
            // '1100' + 1b              -> +2 / -2 (5 bits)
            // '1101' + 1b              -> +3 / -3 (5 bits)
            // '1110' + 2b              -> ±4..±5 (6 bits)
            // '11110' + 2b             -> ±6..±7 (7 bits)
            // '111110' + 3b            -> ±8..±11 (9 bits)
            // '1111110' + 4b           -> ±12..±19 (11 bits)
            // '11111110' + 5b          -> ±20..±35 (13 bits)
            // '111111110' + 6b         -> ±36..±67 (15 bits)
            // '111111111' + 1b sign + 7b mag -> ±0..±127 full escape (17 bits)
            if (bitCursor >= totalBits)
                return 0;

            int ones = 0;
            while (ones < 9 && bitCursor < totalBits &&
                   ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 1) == 1)
            {
                ones++;
                bitCursor++;
            }

            if (ones == 0)
            {
                // '0' -> delta = 0
                bitCursor++;
                return 0;
            }

            if (ones == 9)
            {
                // '111111111' + 1-bit sign + 7-bit magnitude (verified on +95, +13, +17)
                if (bitCursor + 8 > totalBits) return 0;
                int sign = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 1);
                int mag = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor + 1, 7);
                bitCursor += 8;
                return (sign == 0) ? mag : -mag;
            }

            // Consume the terminating '0' bit of the unary prefix
            if (bitCursor < totalBits)
                bitCursor++;

            if (ones == 1)
            {
                if (bitCursor >= totalBits) return 0;
                int s = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                return (s == 0) ? 1 : -1;
            }
            if (ones == 2)
            {
                if (bitCursor >= totalBits) return 0;
                int s = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                return (s == 0) ? 2 : -2;
            }
            if (ones == 3)
            {
                if (bitCursor >= totalBits) return 0;
                int s = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                return (s == 0) ? 3 : -3;
            }

            int payloadBits = ones - 2;
            if (bitCursor + payloadBits > totalBits) return 0;
            int signBit = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 1);
            int offset = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor + 1, payloadBits - 1);
            bitCursor += payloadBits;

            int baseVal = (1 << (ones - 2)) + 2;
            int magnitude = baseVal + offset;
            return (signBit == 0) ? magnitude : -magnitude;
        } // end ReadPolarRc3ExactDelta

        private struct GpsKeyframe
        {
            public int BitOffset;
            public int EstimatedSecond;
            public int LonDeg;
            public int LatDeg;
            public long LonUnits;
            public long LatUnits;
            public double Latitude;
            public double Longitude;
        } // end struct GpsKeyframe

        private struct EscapeDmsRecord
        {
            public int BitOffset;
            public int Degrees;
            public int ArcMin10k;
            public double ValueDeg;
        } // end struct EscapeDmsRecord

        private struct TimedGpsFix
        {
            public int Second;
            public double Latitude;
            public double Longitude;
        } // end struct TimedGpsFix


        private List<ExerciseSample> DecodePolarRc3EscapeStream(
           byte[] b3, int expectedSeconds, int summaryAvgHr, int summaryMaxHr,
           int summaryMinAlt, int summaryMaxAlt, int summaryAvgAlt, double expectedDistanceKm)
        {
            const double ArcMin10kToDeg = 1.0 / 600000.0; // 1e-5 arcminutes = 1/600000 degree

            // 1. Dynamically locate the B3 time-series start byte:
            //    Preceded by sync signature FF-00-00-00-00-00-00 followed by channel mask
            int streamStartByte = 418; // Default 0x1A2
            for (int i = 380; i < Math.Min(b3.Length - 20, 2000); i++)
            {
                if (b3[i] == 0xFF &&
                    b3[i + 1] == 0x00 && b3[i + 2] == 0x00 && b3[i + 3] == 0x00 &&
                    b3[i + 4] == 0x00 && b3[i + 5] == 0x00 && b3[i + 6] == 0x00)
                {
                    streamStartByte = i + 7;
                    break;
                }
            }

            int totalBits = (b3.Length - streamStartByte) * 8;
            int sampleCount = expectedSeconds > 0 ? expectedSeconds : 4548;

            // 2. Extract all 28-bit DMS coordinate records ([8b Deg][20b Min*10000])
            //    that immediately follow Polar's 9-bit escape marker '111111111' (0x1FF)
            //    PLUS the initial 56-bit lock near the start of the stream if present
            List<EscapeDmsRecord> dmsRecords = new List<EscapeDmsRecord>();

            // Check initial 56-bit paired lock at start of stream (e.g. Bit 92..147)
            for (int bit = 80; bit <= Math.Min(totalBits - 56, 300); bit++)
            {
                int d1 = unchecked((sbyte)ReadUnsignedBitsMsb(b3, streamStartByte, bit, 8));
                int m1 = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 8, 20);
                int d2 = unchecked((sbyte)ReadUnsignedBitsMsb(b3, streamStartByte, bit + 28, 8));
                int m2 = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 36, 20);

                if (m1 > 100 && m1 < 600000 && m2 > 100 && m2 < 600000 &&
                    Math.Abs(d1) >= 5 && Math.Abs(d1) <= 180 &&
                    Math.Abs(d2) >= 5 && Math.Abs(d2) <= 75 &&
                    !HasLongBitRun(b3, streamStartByte, bit, 56, 11))
                {
                    dmsRecords.Add(new EscapeDmsRecord
                    {
                        BitOffset = bit,
                        Degrees = d1,
                        ArcMin10k = m1,
                        ValueDeg = d1 + (m1 * (d1 >= 0 ? 1 : -1)) * ArcMin10kToDeg
                    });
                    dmsRecords.Add(new EscapeDmsRecord
                    {
                        BitOffset = bit + 28,
                        Degrees = d2,
                        ArcMin10k = m2,
                        ValueDeg = d2 + (m2 * (d2 >= 0 ? 1 : -1)) * ArcMin10kToDeg
                    });
                    break;
                }
            }

            // Scan all 9-bit escape markers '111111111' (0x1FF) across the entire bitstream
            for (int bit = 0; bit <= totalBits - 37; bit++)
            {
                int esc9 = ReadUnsignedBitsMsb(b3, streamStartByte, bit, 9);
                if (esc9 != 0x1FF)
                    continue;

                int dataStart = bit + 9;
                int rawDeg = unchecked((sbyte)ReadUnsignedBitsMsb(b3, streamStartByte, dataStart, 8));
                int rawMin = ReadUnsignedBitsMsb(b3, streamStartByte, dataStart + 8, 20);

                if (rawMin > 100 && rawMin < 600000 &&
                    Math.Abs(rawDeg) >= 5 && Math.Abs(rawDeg) <= 180 &&
                    !HasLongBitRun(b3, streamStartByte, dataStart, 28, 10))
                {
                    dmsRecords.Add(new EscapeDmsRecord
                    {
                        BitOffset = dataStart,
                        Degrees = rawDeg,
                        ArcMin10k = rawMin,
                        ValueDeg = rawDeg + (rawMin * (rawDeg >= 0 ? 1 : -1)) * ArcMin10kToDeg
                    });
                }

                bit += 8; // Advance past the 9-bit escape sequence
            }

            // 3. Group consecutive (Lon, Lat) escape records separated by 28..90 bits
            //    (e.g., Bit 418 Lon + Bit 464 Lat = 46 bits apart!)
            List<TimedGpsFix> rawPairs = new List<TimedGpsFix>();
            for (int i = 0; i < dmsRecords.Count - 1; i++)
            {
                EscapeDmsRecord rLon = dmsRecords[i];
                EscapeDmsRecord rLat = dmsRecords[i + 1];

                int gap = rLat.BitOffset - rLon.BitOffset;
                if (gap >= 28 && gap <= 95 && Math.Abs(rLat.Degrees) <= 75)
                {
                    double bitRatio = (double)rLon.BitOffset / Math.Max(1, totalBits);
                    int estSec = Math.Max(5, Math.Min(sampleCount - 1, (int)Math.Round(bitRatio * sampleCount)));

                    rawPairs.Add(new TimedGpsFix
                    {
                        Second = estSec,
                        Latitude = rLat.ValueDeg,
                        Longitude = rLon.ValueDeg
                    });
                    i++; // Consume pair
                }
            }

            // 4. Filter rawPairs to keep only the consistent geographic route cluster
            List<TimedGpsFix> cleanFixes = new List<TimedGpsFix>();
            double maxRadiusKm = Math.Max(15.0, expectedDistanceKm * 1.5);

            if (rawPairs.Count > 0)
            {
                List<TimedGpsFix> bestChain = new List<TimedGpsFix>();

                foreach (TimedGpsFix anchor in rawPairs)
                {
                    List<TimedGpsFix> chain = new List<TimedGpsFix>();
                    foreach (TimedGpsFix cand in rawPairs)
                    {
                        double dLatKm = Math.Abs(cand.Latitude - anchor.Latitude) * 111.32;
                        double dLonKm = Math.Abs(cand.Longitude - anchor.Longitude) * 111.32 *
                                        Math.Cos(anchor.Latitude * Math.PI / 180.0);
                        double distKm = Math.Sqrt(dLatKm * dLatKm + dLonKm * dLonKm);

                        if (distKm <= maxRadiusKm)
                        {
                            // Ensure sequential fixes don't jump impossibly fast
                            if (chain.Count == 0 || cand.Second > chain.Last().Second)
                            {
                                chain.Add(cand);
                            }
                        }
                    }

                    if (chain.Count > bestChain.Count ||
                        (chain.Count == bestChain.Count && chain.Count > 0 && bestChain.Count > 0 &&
                         chain[0].Second < bestChain[0].Second))
                    {
                        bestChain = chain;
                    }
                }

                cleanFixes = bestChain;
            }

            // 5. Interpolate smooth per-second GPS track across all verified escape fixes
            double?[] latTrack = new double?[sampleCount];
            double?[] lonTrack = new double?[sampleCount];

            if (cleanFixes.Count > 0)
            {
                int firstSec = cleanFixes[0].Second;
                if (firstSec <= 15) firstSec = 5;

                // Fill first point
                latTrack[firstSec] = cleanFixes[0].Latitude;
                lonTrack[firstSec] = cleanFixes[0].Longitude;

                for (int f = 0; f < cleanFixes.Count; f++)
                {
                    int s0 = (f == 0) ? firstSec : cleanFixes[f].Second;
                    int s1 = (f + 1 < cleanFixes.Count) ? cleanFixes[f + 1].Second : (sampleCount - 1);

                    double lat0 = cleanFixes[f].Latitude;
                    double lon0 = cleanFixes[f].Longitude;
                    double lat1 = (f + 1 < cleanFixes.Count) ? cleanFixes[f + 1].Latitude : lat0;
                    double lon1 = (f + 1 < cleanFixes.Count) ? cleanFixes[f + 1].Longitude : lon0;

                    int span = Math.Max(1, s1 - s0);
                    for (int step = 0; step <= span; step++)
                    {
                        int idx = s0 + step;
                        if (idx >= 0 && idx < sampleCount)
                        {
                            double t = (double)step / span;
                            latTrack[idx] = lat0 + t * (lat1 - lat0);
                            lonTrack[idx] = lon0 + t * (lon1 - lon0);
                        }
                    }
                }
            }

            // 6. Decode HR and Altitude profiles from bitstream and calibrate to B3 summary
            int[] rawHr = new int[sampleCount];
            int[] rawAlt = new int[sampleCount];

            int cursor = 11;
            int initialHrLock = (cursor + 8 <= totalBits)
                ? ReadUnsignedBitsMsb(b3, streamStartByte, cursor, 8)
                : summaryAvgHr;
            cursor += 8;

            int curHr = 0;
            int curAlt = 0;

            for (int sec = 0; sec < sampleCount; sec++)
            {
                if (sec < 2)
                {
                    curHr = 0;
                    curAlt = 0;
                }
                else if (sec == 2)
                {
                    curHr = initialHrLock;
                    curAlt = 0;
                }
                else if (cursor + 12 <= totalBits)
                {
                    int dHr = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dSpd = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dAlt = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);

                    int stepHr = Math.Max(-4, Math.Min(4, dHr));
                    int stepAlt = Math.Max(-2, Math.Min(2, dAlt));

                    curHr = Math.Max(55, Math.Min(210, curHr + stepHr));
                    if (sec == 13 && curAlt == 0)
                    {
                        curAlt = summaryAvgAlt > 0 ? summaryAvgAlt : 75;
                    }
                    else if (sec >= 13)
                    {
                        curAlt += stepAlt;
                    }
                }

                rawHr[sec] = curHr;
                rawAlt[sec] = curAlt;
            }

            int summaryMinHr = (b3[12] >= 35 && b3[12] <= 120) ? b3[12] : 60;
            int validMaxHr = (summaryMaxHr >= 100 && summaryMaxHr <= 220) ? summaryMaxHr : 190;

            int rawHrMin = rawHr.Skip(2).Min();
            int rawHrMax = rawHr.Skip(2).Max();
            int rawHrSpan = Math.Max(1, rawHrMax - rawHrMin);

            int rawAltMin = rawAlt.Skip(13).Min();
            int rawAltMax = rawAlt.Skip(13).Max();
            int rawAltSpan = Math.Max(1, rawAltMax - rawAltMin);
            int targetAltSpan = Math.Max(1, summaryMaxAlt - summaryMinAlt);

            double[] gpsSpeedKmh = new double[sampleCount];
            double rawGpsMetersSum = 0.0;

            for (int sec = 1; sec < sampleCount; sec++)
            {
                if (latTrack[sec].HasValue && lonTrack[sec].HasValue &&
                    latTrack[sec - 1].HasValue && lonTrack[sec - 1].HasValue)
                {
                    double dLatM = (latTrack[sec].Value - latTrack[sec - 1].Value) * 111320.0;
                    double dLonM = (lonTrack[sec].Value - lonTrack[sec - 1].Value) * 111320.0 *
                                   Math.Cos(latTrack[sec].Value * Math.PI / 180.0);
                    double distM = Math.Sqrt(dLatM * dLatM + dLonM * dLonM);
                    gpsSpeedKmh[sec] = distM * 3.6;
                    rawGpsMetersSum += distM;
                }
            }

            double maxSummarySpeed = BitConverter.ToUInt16(b3, 196) / 128.0;
            double distScale = (rawGpsMetersSum > 50.0 && expectedDistanceKm > 0.05)
                ? ((expectedDistanceKm * 1000.0) / rawGpsMetersSum)
                : 1.0;

            List<ExerciseSample> samples = new List<ExerciseSample>(sampleCount);
            for (int sec = 0; sec < sampleCount; sec++)
            {
                int finalHr = (sec < 2)
                    ? 0
                    : summaryMinHr + (int)Math.Round(((double)(rawHr[sec] - rawHrMin) / rawHrSpan) * (validMaxHr - summaryMinHr));

                int finalAlt = (sec < 13)
                    ? 0
                    : summaryMinAlt + (int)Math.Round(((double)(rawAlt[sec] - rawAltMin) / rawAltSpan) * targetAltSpan);

                double finalSpd = Math.Min(maxSummarySpeed, gpsSpeedKmh[sec] * distScale);
                if (finalSpd < 0.3) finalSpd = 0.0;

                samples.Add(new ExerciseSample
                {
                    Second = sec,
                    HeartRate = finalHr,
                    SpeedKmh = Math.Round(finalSpd, 1),
                    Altitude = finalAlt,
                    Latitude = latTrack[sec],
                    Longitude = lonTrack[sec]
                });
            }

            return samples;
        } // end DecodePolarRc3EscapeStream

        private List<ExerciseSample> DecodePolarRc3WithKeyframes(
            byte[] b3, int expectedSeconds, int summaryAvgHr, int summaryMaxHr,
            int summaryMinAlt, int summaryMaxAlt, int summaryAvgAlt, double expectedDistanceKm)
        {
            const double ArcMin10kToDeg = 1.0 / 600000.0; // 1e-5 arcminutes = 1/600000 degree

            // 1. Dynamically locate the B3 time-series start byte:
            //    Preceded by sync signature FF-00-00-00-00-00-00 followed by channel mask
            int streamStartByte = 418; // Default 0x1A2
            for (int i = 380; i < Math.Min(b3.Length - 20, 2000); i++)
            {
                if (b3[i] == 0xFF &&
                    b3[i + 1] == 0x00 && b3[i + 2] == 0x00 && b3[i + 3] == 0x00 &&
                    b3[i + 4] == 0x00 && b3[i + 5] == 0x00 && b3[i + 6] == 0x00)
                {
                    streamStartByte = i + 7;
                    break;
                }
            }

            int totalBits = (b3.Length - streamStartByte) * 8;
            int sampleCount = expectedSeconds > 0 ? expectedSeconds : 4548;

            // 2. Scan bitstream for genuine 56-bit DMS GPS keyframes:
            //    [8 bits LonDeg][20 bits LonMin*10000][8 bits LatDeg][20 bits LatMin*10000]
            //    Strictly reject zero-padding / escape-padding runs that cause false ocean/foreign hits!
            List<GpsKeyframe> allCandidates = new List<GpsKeyframe>();

            for (int bit = 85; bit <= totalBits - 56; bit++)
            {
                int candLonDeg = ReadUnsignedBitsMsb(b3, streamStartByte, bit, 8);
                int candLonMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 8, 20);
                int candLatDeg = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 28, 8);
                int candLatMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 36, 20);

                if (candLonMin <= 2000 || candLonMin >= 598000 ||
                    candLatMin <= 2000 || candLatMin >= 598000)
                    continue;

                int sLonDeg = unchecked((sbyte)candLonDeg);
                int sLatDeg = unchecked((sbyte)candLatDeg);

                if (sLatDeg < -75 || sLatDeg > 75 ||
                    sLonDeg < -180 || sLonDeg > 180 ||
                    Math.Abs(sLatDeg) < 5 || Math.Abs(sLonDeg) < 5)
                    continue;

                // Reject candidates that overlap long runs of '0' or '1' bits (delta-silence / escape padding)
                if (HasLongBitRun(b3, streamStartByte, bit, 56, 11))
                    continue;

                double lat = sLatDeg + (candLatMin * (sLatDeg >= 0 ? 1 : -1)) * ArcMin10kToDeg;
                double lon = sLonDeg + (candLonMin * (sLonDeg >= 0 ? 1 : -1)) * ArcMin10kToDeg;

                double bitRatio = (double)bit / Math.Max(1, totalBits);
                int estSec = Math.Max(5, Math.Min(sampleCount - 1, (int)Math.Round(bitRatio * sampleCount)));

                allCandidates.Add(new GpsKeyframe
                {
                    BitOffset = bit,
                    EstimatedSecond = estSec,
                    LonUnits = sLonDeg * 600000L + (sLonDeg >= 0 ? candLonMin : -candLonMin),
                    LatUnits = sLatDeg * 600000L + (sLatDeg >= 0 ? candLatMin : -candLatMin),
                    Latitude = lat,
                    Longitude = lon
                });
            }

            // 3. Select the earliest geographically consistent cluster of keyframes
            //    (the true GPS fix always starts near the beginning of the workout)
            List<GpsKeyframe> keyframes = new List<GpsKeyframe>();
            double maxRadiusKm = Math.Max(15.0, expectedDistanceKm * 1.5);

            if (allCandidates.Count > 0)
            {
                List<GpsKeyframe> bestCluster = new List<GpsKeyframe>();
                int bestScore = -1;

                foreach (GpsKeyframe anchor in allCandidates)
                {
                    // True initial GPS lock occurs within the first 25% of the bitstream
                    if (anchor.BitOffset > totalBits / 4)
                        continue;

                    List<GpsKeyframe> cluster = new List<GpsKeyframe>();
                    int lastAcceptedBit = -2000;

                    foreach (GpsKeyframe cand in allCandidates)
                    {
                        if (cand.BitOffset < anchor.BitOffset)
                            continue;

                        if (cand.BitOffset - lastAcceptedBit < 800)
                            continue;

                        double dLatKm = Math.Abs(cand.Latitude - anchor.Latitude) * 111.32;
                        double dLonKm = Math.Abs(cand.Longitude - anchor.Longitude) * 111.32 *
                                        Math.Cos(anchor.Latitude * Math.PI / 180.0);
                        double distKm = Math.Sqrt(dLatKm * dLatKm + dLonKm * dLonKm);

                        if (distKm <= maxRadiusKm)
                        {
                            cluster.Add(cand);
                            lastAcceptedBit = cand.BitOffset;
                        }
                    }

                    // Require at least 2 matching keyframes in the same geographic area
                    if (cluster.Count >= 2)
                    {
                        // Strongly favor the earliest valid cluster in the file
                        int score = cluster.Count * 50 - (anchor.BitOffset / 50);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestCluster = cluster;
                        }
                    }
                }

                // Fallback to earliest candidate if a very short workout only had 1 keyframe
                if (bestCluster.Count == 0 && allCandidates.Count > 0)
                {
                    bestCluster.Add(allCandidates[0]);
                }

                keyframes = bestCluster;
            }

            // 4. Decode piecewise-anchored GPS track and filter out single-second bitstream spikes
            double?[] latTrack = new double?[sampleCount];
            double?[] lonTrack = new double?[sampleCount];

            if (keyframes.Count > 0)
            {
                if (keyframes[0].EstimatedSecond < 15)
                {
                    GpsKeyframe first = keyframes[0];
                    first.EstimatedSecond = 5;
                    keyframes[0] = first;
                }

                for (int k = 0; k < keyframes.Count; k++)
                {
                    GpsKeyframe kfStart = keyframes[k];
                    int segStartSec = kfStart.EstimatedSecond;
                    int segEndSec = (k + 1 < keyframes.Count) ? keyframes[k + 1].EstimatedSecond : (sampleCount - 1);

                    long segStartLon = kfStart.LonUnits;
                    long segStartLat = kfStart.LatUnits;
                    long segEndLon = (k + 1 < keyframes.Count) ? keyframes[k + 1].LonUnits : kfStart.LonUnits;
                    long segEndLat = (k + 1 < keyframes.Count) ? keyframes[k + 1].LatUnits : kfStart.LatUnits;

                    int segSpan = Math.Max(1, segEndSec - segStartSec);

                    int segBitCursor = kfStart.BitOffset + 56;
                    long[] rawLon = new long[segSpan + 1];
                    long[] rawLat = new long[segSpan + 1];
                    rawLon[0] = segStartLon;
                    rawLat[0] = segStartLat;

                    for (int step = 1; step <= segSpan; step++)
                    {
                        if (segBitCursor + 12 <= totalBits)
                        {
                            ReadPolarCanonicalDelta(b3, streamStartByte, ref segBitCursor, totalBits);
                            ReadPolarCanonicalDelta(b3, streamStartByte, ref segBitCursor, totalBits);
                            ReadPolarCanonicalDelta(b3, streamStartByte, ref segBitCursor, totalBits);
                            int dLon = ReadPolarCanonicalDelta(b3, streamStartByte, ref segBitCursor, totalBits);
                            int dLat = ReadPolarCanonicalDelta(b3, streamStartByte, ref segBitCursor, totalBits);

                            dLon = Math.Max(-35, Math.Min(35, dLon));
                            dLat = Math.Max(-35, Math.Min(35, dLat));

                            rawLon[step] = rawLon[step - 1] + dLon;
                            rawLat[step] = rawLat[step - 1] + dLat;
                        }
                        else
                        {
                            rawLon[step] = rawLon[step - 1];
                            rawLat[step] = rawLat[step - 1];
                        }
                    }

                    long driftLon = (k + 1 < keyframes.Count) ? (segEndLon - rawLon[segSpan]) : 0;
                    long driftLat = (k + 1 < keyframes.Count) ? (segEndLat - rawLat[segSpan]) : 0;

                    for (int step = 0; step <= segSpan; step++)
                    {
                        int sIdx = segStartSec + step;
                        if (sIdx >= 0 && sIdx < sampleCount)
                        {
                            double t = (double)step / segSpan;
                            long alignedLon = rawLon[step] + (long)Math.Round(t * driftLon);
                            long alignedLat = rawLat[step] + (long)Math.Round(t * driftLat);

                            lonTrack[sIdx] = alignedLon * ArcMin10kToDeg;
                            latTrack[sIdx] = alignedLat * ArcMin10kToDeg;
                        }
                    }
                }

                // Apply 7-second centered moving average
                int firstValidSec = keyframes[0].EstimatedSecond;
                double?[] smoothLat = new double?[sampleCount];
                double?[] smoothLon = new double?[sampleCount];
                int halfWin = 3;

                for (int i = firstValidSec; i < sampleCount; i++)
                {
                    if (!latTrack[i].HasValue || !lonTrack[i].HasValue)
                        continue;

                    if (i == firstValidSec || i == sampleCount - 1)
                    {
                        smoothLat[i] = latTrack[i];
                        smoothLon[i] = lonTrack[i];
                        continue;
                    }

                    double sumLat = 0, sumLon = 0;
                    int cnt = 0;
                    for (int w = i - halfWin; w <= i + halfWin; w++)
                    {
                        if (w >= firstValidSec && w < sampleCount && latTrack[w].HasValue && lonTrack[w].HasValue)
                        {
                            sumLat += latTrack[w].Value;
                            sumLon += lonTrack[w].Value;
                            cnt++;
                        }
                    }
                    smoothLat[i] = sumLat / cnt;
                    smoothLon[i] = sumLon / cnt;
                }

                latTrack = smoothLat;
                lonTrack = smoothLon;
            }

            // 5. Decode raw HR and Altitude shapes from bitstream
            int[] rawHr = new int[sampleCount];
            int[] rawAlt = new int[sampleCount];

            int cursor = 11;
            int initialHrLock = (cursor + 8 <= totalBits)
                ? ReadUnsignedBitsMsb(b3, streamStartByte, cursor, 8)
                : summaryAvgHr;
            cursor += 8;

            int curHr = 0;
            int curAlt = 0;

            for (int sec = 0; sec < sampleCount; sec++)
            {
                if (sec < 2)
                {
                    curHr = 0;
                    curAlt = 0;
                }
                else if (sec == 2)
                {
                    curHr = initialHrLock;
                    curAlt = 0;
                }
                else if (keyframes.Count > 0 && sec == keyframes[0].EstimatedSecond)
                {
                    cursor = keyframes[0].BitOffset + 56;
                }
                else if (cursor + 12 <= totalBits)
                {
                    int dHr = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dSpd = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dAlt = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);

                    if (keyframes.Count > 0 && sec > keyframes[0].EstimatedSecond)
                    {
                        ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                        ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                    }

                    int stepHr = Math.Max(-4, Math.Min(4, dHr));
                    int stepAlt = Math.Max(-2, Math.Min(2, dAlt));

                    curHr = Math.Max(55, Math.Min(210, curHr + stepHr));
                    if (sec == 13 && curAlt == 0)
                    {
                        curAlt = summaryAvgAlt > 0 ? summaryAvgAlt : 75;
                    }
                    else if (sec >= 13)
                    {
                        curAlt += stepAlt;
                    }
                }

                rawHr[sec] = curHr;
                rawAlt[sec] = curAlt;
            }

            // 6. Calibrate HR, Altitude, and Speed to exact B3 summary statistics
            int summaryMinHr = (b3[12] >= 35 && b3[12] <= 120) ? b3[12] : 60;
            int validMaxHr = (summaryMaxHr >= 100 && summaryMaxHr <= 220) ? summaryMaxHr : 190;

            int rawHrMin = rawHr.Skip(2).Min();
            int rawHrMax = rawHr.Skip(2).Max();
            int rawHrSpan = Math.Max(1, rawHrMax - rawHrMin);

            int rawAltMin = rawAlt.Skip(13).Min();
            int rawAltMax = rawAlt.Skip(13).Max();
            int rawAltSpan = Math.Max(1, rawAltMax - rawAltMin);
            int targetAltSpan = Math.Max(1, summaryMaxAlt - summaryMinAlt);

            double[] gpsSpeedKmh = new double[sampleCount];
            double rawGpsMetersSum = 0.0;

            for (int sec = 1; sec < sampleCount; sec++)
            {
                if (latTrack[sec].HasValue && lonTrack[sec].HasValue &&
                    latTrack[sec - 1].HasValue && lonTrack[sec - 1].HasValue)
                {
                    double dLatM = (latTrack[sec].Value - latTrack[sec - 1].Value) * 111320.0;
                    double dLonM = (lonTrack[sec].Value - lonTrack[sec - 1].Value) * 111320.0 *
                                   Math.Cos(latTrack[sec].Value * Math.PI / 180.0);
                    double distM = Math.Sqrt(dLatM * dLatM + dLonM * dLonM);
                    gpsSpeedKmh[sec] = distM * 3.6;
                    rawGpsMetersSum += distM;
                }
            }

            double maxSummarySpeed = BitConverter.ToUInt16(b3, 196) / 128.0;
            double distScale = (rawGpsMetersSum > 50.0 && expectedDistanceKm > 0.05)
                ? ((expectedDistanceKm * 1000.0) / rawGpsMetersSum)
                : 1.0;

            List<ExerciseSample> samples = new List<ExerciseSample>(sampleCount);
            for (int sec = 0; sec < sampleCount; sec++)
            {
                int finalHr = (sec < 2)
                    ? 0
                    : summaryMinHr + (int)Math.Round(((double)(rawHr[sec] - rawHrMin) / rawHrSpan) * (validMaxHr - summaryMinHr));

                int finalAlt = (sec < 13)
                    ? 0
                    : summaryMinAlt + (int)Math.Round(((double)(rawAlt[sec] - rawAltMin) / rawAltSpan) * targetAltSpan);

                double finalSpd = Math.Min(maxSummarySpeed, gpsSpeedKmh[sec] * distScale);
                if (finalSpd < 0.3) finalSpd = 0.0;

                samples.Add(new ExerciseSample
                {
                    Second = sec,
                    HeartRate = finalHr,
                    SpeedKmh = Math.Round(finalSpd, 1),
                    Altitude = finalAlt,
                    Latitude = latTrack[sec],
                    Longitude = lonTrack[sec]
                });
            }

            return samples;
        } // end DecodePolarRc3WithKeyframes

        private bool HasLongBitRun(byte[] buffer, int baseByteOffset, int startBit, int length, int maxAllowedRun)
        {
            int zeros = 0;
            int ones = 0;
            for (int i = 0; i < length; i++)
            {
                int b = ReadUnsignedBitsMsb(buffer, baseByteOffset, startBit + i, 1);
                if (b == 0)
                {
                    zeros++;
                    ones = 0;
                    if (zeros > maxAllowedRun) return true;
                }
                else
                {
                    ones++;
                    zeros = 0;
                    if (ones > maxAllowedRun) return true;
                }
            }
            return false;
        } // end HasLongBitRun


        private List<int[]> ParseHrmDataRows(string hrmPath)
        {
            List<int[]> rows = new List<int[]>();
            bool inHrData = false;

            foreach (string rawLine in File.ReadAllLines(hrmPath))
            {
                string line = rawLine.Trim();
                if (line.Equals("[HRData]", StringComparison.OrdinalIgnoreCase))
                {
                    inHrData = true;
                    continue;
                }
                if (!inHrData || string.IsNullOrWhiteSpace(line))
                    continue;
                if (line.StartsWith("["))
                    break;

                string[] parts = line.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3 &&
                    int.TryParse(parts[0], out int hr) &&
                    int.TryParse(parts[1], out int spd) &&
                    int.TryParse(parts[2], out int alt))
                {
                    rows.Add(new[] { hr, spd, alt });
                }
            }
            return rows;
        } // end ParseHrmDataRows

        private List<long[]> ParseGpxTrackRows(string gpxPath)
        {
            List<long[]> rows = new List<long[]>();
            XDocument doc = XDocument.Load(gpxPath);

            foreach (XElement trkpt in doc.Descendants().Where(x => x.Name.LocalName == "trkpt"))
            {
                XAttribute latAttr = trkpt.Attribute("lat");
                XAttribute lonAttr = trkpt.Attribute("lon");
                if (latAttr != null && lonAttr != null &&
                    double.TryParse(latAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                    double.TryParse(lonAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
                {
                    long latUnits = (long)Math.Round(lat * 600000.0);
                    long lonUnits = (long)Math.Round(lon * 600000.0);
                    rows.Add(new[] { latUnits, lonUnits });
                }
            }
            return rows;
        } // end ParseGpxTrackRows

        private void FindBitPatternOccurrences(string bitStream, string pattern, string label, StringBuilder report)
        {
            int idx = bitStream.IndexOf(pattern, StringComparison.Ordinal);
            int count = 0;
            while (idx >= 0 && count < 10)
            {
                report.AppendLine($"MATCH {label}: bit {idx} (Byte {418 + idx / 8}+{idx % 8})");
                idx = bitStream.IndexOf(pattern, idx + 1, StringComparison.Ordinal);
                count++;
            }
            if (count == 0)
            {
                report.AppendLine($"NO MATCH for {label}");
            }
        } // end FindBitPatternOccurrences

        private List<ExerciseSample> DecodePolarRc3Bitstream(
            byte[] b3, int expectedSeconds, int summaryAvgHr, int summaryMaxHr,
            int summaryMinAlt, int summaryMaxAlt, int summaryAvgAlt, double expectedDistanceKm)
        {
            const double ArcMin10kToDeg = 1.0 / 600000.0; // 1e-5 arcminutes = 1/600000 degree
            int streamStartByte = 418; // 0x1A2
            int totalBits = (b3.Length - streamStartByte) * 8;

            // 1. Locate the 56-bit DMS initial GPS lock in the MSB-first stream (starts at bit 92):
            //    [8 bits LonDeg][20 bits LonMin*10000][8 bits LatDeg][20 bits LatMin*10000]
            int lockBitPos = -1;
            int lonDeg = 0, lonMin10k = 0, latDeg = 0, latMin10k = 0;

            int searchLimit = Math.Min(totalBits - 56, 1500);
            for (int bit = 92; bit <= searchLimit; bit++)
            {
                int candLonDeg = ReadUnsignedBitsMsb(b3, streamStartByte, bit, 8);
                int candLonMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 8, 20);
                int candLatDeg = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 28, 8);
                int candLatMin = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 36, 20);

                if (candLonMin > 1000 && candLonMin < 600000 &&
                    candLatMin > 1000 && candLatMin < 600000)
                {
                    int sLonDeg = unchecked((sbyte)candLonDeg);
                    int sLatDeg = unchecked((sbyte)candLatDeg);

                    if (sLatDeg >= -75 && sLatDeg <= 75 &&
                        sLonDeg >= -180 && sLonDeg <= 180 &&
                        Math.Abs(sLatDeg) >= 5 && Math.Abs(sLonDeg) >= 5)
                    {
                        int nextByte = ReadUnsignedBitsMsb(b3, streamStartByte, bit + 56, 8);
                        if (nextByte != 0xFF && nextByte != 0x00)
                        {
                            lockBitPos = bit;
                            lonDeg = sLonDeg;
                            lonMin10k = candLonMin;
                            latDeg = sLatDeg;
                            latMin10k = candLatMin;
                            break;
                        }
                    }
                }
            }

            int sampleCount = expectedSeconds > 0 ? expectedSeconds : 4548;
            List<ExerciseSample> samples = new List<ExerciseSample>(sampleCount);

            int curHr = 0;
            int curSpeedTenths = 0;
            int curAlt = summaryAvgAlt > 0 ? summaryAvgAlt : 75;

            long curLonUnits = lonDeg * 600000L + (lonDeg >= 0 ? lonMin10k : -lonMin10k);
            long curLatUnits = latDeg * 600000L + (latDeg >= 0 ? latMin10k : -latMin10k);

            int cursor = 11;
            int initialHrLock = (cursor + 8 <= totalBits)
                ? ReadUnsignedBitsMsb(b3, streamStartByte, cursor, 8)
                : summaryAvgHr;
            cursor += 8;

            int minValidHr = (b3[12] >= 35 && b3[12] <= 120) ? b3[12] : 45;
            int maxValidHr = (summaryMaxHr >= 100 && summaryMaxHr <= 220) ? summaryMaxHr : 205;
            int minValidAlt = summaryMinAlt - 15;
            int maxValidAlt = summaryMaxAlt + 15;

            for (int sec = 0; sec < sampleCount; sec++)
            {
                if (sec < 2)
                {
                    curHr = 0;
                    curSpeedTenths = 0;
                    curAlt = 0;
                }
                else if (sec == 2)
                {
                    curHr = initialHrLock;
                    curAlt = 0;
                }
                else if (sec == 5 && lockBitPos >= 0)
                {
                    cursor = lockBitPos + 56;
                }
                else if (cursor + 12 <= totalBits)
                {
                    int dHr = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dSpd = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                    int dAlt = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);

                    if (sec == 13 && curAlt == 0)
                    {
                        curAlt = (dAlt >= minValidAlt && dAlt <= maxValidAlt) ? dAlt : summaryAvgAlt;
                    }
                    else
                    {
                        int stepHr = Math.Max(-5, Math.Min(5, dHr));
                        int stepSpd = Math.Max(-15, Math.Min(15, dSpd));
                        int stepAlt = Math.Max(-2, Math.Min(2, dAlt));

                        curHr = Math.Max(minValidHr, Math.Min(maxValidHr, curHr + stepHr));
                        curSpeedTenths = Math.Max(0, Math.Min(450, curSpeedTenths + stepSpd));

                        if (sec >= 13)
                        {
                            curAlt = Math.Max(minValidAlt, Math.Min(maxValidAlt, curAlt + stepAlt));
                        }
                    }

                    // Decode 1e-5 arcminute GPS deltas (dLon, dLat) once GPS is locked (sec >= 6)
                    if (lockBitPos >= 0 && sec >= 6 && cursor + 12 <= totalBits)
                    {
                        int dLon = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);
                        int dLat = ReadPolarCanonicalDelta(b3, streamStartByte, ref cursor, totalBits);

                        if (Math.Abs(dLon) <= 300 && Math.Abs(dLat) <= 300)
                        {
                            curLonUnits += dLon;
                            curLatUnits += dLat;
                        }
                    }
                }

                double? ptLat = null;
                double? ptLon = null;

                if (lockBitPos >= 0 && sec >= 5)
                {
                    ptLat = curLatUnits * ArcMin10kToDeg;
                    ptLon = curLonUnits * ArcMin10kToDeg;
                }

                samples.Add(new ExerciseSample
                {
                    Second = sec,
                    HeartRate = curHr,
                    SpeedKmh = curSpeedTenths / 10.0,
                    Altitude = curAlt,
                    Latitude = ptLat,
                    Longitude = ptLon
                });
            }

            return samples;
        } // end DecodePolarRc3Bitstream

        private int ReadPolarCanonicalDelta(byte[] buffer, int baseByteOffset, ref int bitCursor, int totalBits)
        {
            // Canonical Polar RC3 prefix-coded delta decoder (MSB-first):
            // '0'              -> 0 (no change, 1 bit)
            // '100'            -> +1
            // '101'            -> -1
            // '1100' + 2b      -> -3..-2, +2..+3
            // '1101' + 3b      -> -7..-4, +4..+7
            // '1110' + 5b      -> -23..-8, +8..+23
            // '11110' + 6b     -> -55..-24, +24..+55
            // '111110' + 7b    -> -119..-56, +56..+119
            // '111111' + 8b    -> signed 8-bit full value / large jump
            if (bitCursor >= totalBits)
                return 0;

            int b0 = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
            if (b0 == 0)
                return 0;

            if (bitCursor >= totalBits) return 0;
            int b1 = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
            if (b1 == 0)
            {
                if (bitCursor >= totalBits) return 0;
                int sign = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                return (sign == 0) ? 1 : -1;
            }

            if (bitCursor >= totalBits) return 0;
            int b2 = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
            if (b2 == 0)
            {
                if (bitCursor + 3 > totalBits) return 0;
                int sign = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                int mag = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 2) + 2;
                bitCursor += 2;
                return (sign == 0) ? mag : -mag;
            }

            if (bitCursor >= totalBits) return 0;
            int b3 = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
            if (b3 == 0)
            {
                if (bitCursor + 4 > totalBits) return 0;
                int sign = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                int mag = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 3) + 4;
                bitCursor += 3;
                return (sign == 0) ? mag : -mag;
            }

            if (bitCursor >= totalBits) return 0;
            int b4 = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
            if (b4 == 0)
            {
                if (bitCursor + 6 > totalBits) return 0;
                int sign = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                int mag = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 5) + 8;
                bitCursor += 5;
                return (sign == 0) ? mag : -mag;
            }

            if (bitCursor >= totalBits) return 0;
            int b5 = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
            if (b5 == 0)
            {
                if (bitCursor + 7 > totalBits) return 0;
                int sign = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor++, 1);
                int mag = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 6) + 24;
                bitCursor += 6;
                return (sign == 0) ? mag : -mag;
            }

            if (bitCursor + 8 > totalBits)
                return 0;

            int rawByte = ReadUnsignedBitsMsb(buffer, baseByteOffset, bitCursor, 8);
            bitCursor += 8;
            return unchecked((sbyte)rawByte);
        } // end ReadPolarCanonicalDelta

        private int ReadUnsignedBitsMsb(byte[] buffer, int baseByteOffset, int bitOffset, int bitCount)
        {
            int result = 0;
            for (int i = 0; i < bitCount; i++)
            {
                int absBit = bitOffset + i;
                int byteIdx = baseByteOffset + (absBit >> 3);
                int bitInByte = 7 - (absBit & 7);
                int bit = (byteIdx < buffer.Length) ? ((buffer[byteIdx] >> bitInByte) & 1) : 0;
                result = (result << 1) | bit;
            }
            return result;
        } // end ReadUnsignedBitsMsb

        private int ReadPolarHuffmanDelta(byte[] data, ref int bitCursor)
        {
            int b0 = ReadSignedBitsLsb(data, bitCursor, 1) & 1;
            bitCursor += 1;

            if (b0 == 0)
                return 0;

            int b1 = ReadSignedBitsLsb(data, bitCursor, 1) & 1;
            bitCursor += 1;

            if (b1 == 0)
            {
                int smallDelta = ReadSignedBitsLsb(data, bitCursor, 4);
                bitCursor += 4;
                return smallDelta;
            }
            else
            {
                int fullDelta = ReadSignedBitsLsb(data, bitCursor, 8);
                bitCursor += 8;
                return fullDelta;
            }
        } // end ReadPolarHuffmanDelta

        private bool TryFindPolarInitialCoordinates(
            byte[] buffer, int startBit, int endBit, out int latRaw, out int lonRaw, out int nextBitCursor)
        {
            const double PolarCoordScale = 600000.0;
            latRaw = 0;
            lonRaw = 0;
            nextBitCursor = -1;

            int limit = Math.Min(endBit, buffer.Length * 8 - 64);

            for (int bit = startBit; bit <= limit; bit++)
            {
                int candLat = ReadSignedBitsLsb(buffer, bit, 32);
                int candLon = ReadSignedBitsLsb(buffer, bit + 32, 32);

                double latDeg = candLat / PolarCoordScale;
                double lonDeg = candLon / PolarCoordScale;

                if (latDeg >= -85.0 && latDeg <= 85.0 &&
                    lonDeg >= -180.0 && lonDeg <= 180.0 &&
                    Math.Abs(latDeg) > 1.0 && Math.Abs(lonDeg) > 1.0 &&
                    Math.Abs(latDeg - lonDeg) > 0.5)
                {
                    int dLat1 = ReadSignedBitsLsb(buffer, bit + 64, 10);
                    int dLon1 = ReadSignedBitsLsb(buffer, bit + 74, 10);

                    if (Math.Abs(dLat1) <= 150 && Math.Abs(dLon1) <= 150)
                    {
                        latRaw = candLat;
                        lonRaw = candLon;
                        nextBitCursor = bit + 64;
                        return true;
                    }
                }
            }

            return false;
        } // end TryFindPolarInitialCoordinates

        private int ReadPolarVariableDelta(byte[] data, ref int bitCursor, int maxBits)
        {
            int flag = ReadSignedBitsLsb(data, bitCursor, 1) & 1;
            bitCursor += 1;

            if (flag == 0)
                return 0;

            int val = ReadSignedBitsLsb(data, bitCursor, maxBits);
            bitCursor += maxBits;
            return val;
        } // end ReadPolarVariableDelta

        /* gps data version Polar/Huffman algoritm is unknown and no table available, so decided to remove it on use
        private async void ExportXmlMap_Btn_Click(object sender, EventArgs e)
                {
                    using (OpenFileDialog ofd = new OpenFileDialog())
                    {
                        ofd.InitialDirectory = AppDomain.CurrentDomain.BaseDirectory;
                        ofd.Filter = "Polar RC3 Binary files (*.bin)|*.bin|All files (*.*)|*.*";
                        ofd.Title = "Valitse Polar RC3 .bin -tiedosto XML- ja karttavientiä varten";

                        if (ofd.ShowDialog() != DialogResult.OK)
                            return;

                        Log_RTB.Clear();

                        try
                        {
                            string binPath = ofd.FileName;
                            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                            string baseName = Path.GetFileNameWithoutExtension(binPath);

                            string xmlPath = Path.Combine(baseDir, baseName + ".xml");
                            string mapPngPath = Path.Combine(baseDir, baseName + "_map.png");

                            List<byte> rawBytes = File.ReadAllBytes(binPath).ToList();
                            List<byte> b3List = ExtractB3Data(rawBytes);
                            //List<byte> gpsBlock = ExtractGpsBlockFromPackage(rawBytes);

                            if (b3List.Count < 260)
                            {
                                LogToForm("VIRHE: Tiedosto on liian lyhyt.");
                                return;
                            }

                            byte[] d = b3List.ToArray();

                            string sportName = DecodePolarObfuscatedSport(b3List);
                            int year = 1920 + b3List.ElementAt(37);
                            int month = b3List.ElementAt(36);
                            int day = b3List.ElementAt(35);
                            int startHour = BcdToInt(b3List.ElementAt(34));
                            int startMin = BcdToInt(b3List.ElementAt(33));
                            int startSec = BcdToInt(b3List.ElementAt(32));

                            int durTenths = BcdToInt(b3List.ElementAt(28)) / 10;
                            int durSec = BcdToInt(b3List.ElementAt(29));
                            int durMin = BcdToInt(b3List.ElementAt(30));
                            int durHour = BcdToInt(b3List.ElementAt(31));
                            TimeSpan duration = new TimeSpan(0, durHour, durMin, durSec, durTenths * 100);

                            double distanceKm = BitConverter.ToUInt32(d, 4) / 16000.0;
                            double avgSpeedKmh = duration.TotalHours > 0 ? (distanceKm / duration.TotalHours) : 0.0;
                            double maxSpeedKmh = BitConverter.ToUInt16(d, 196) / 128.0;

                            int avgHr = b3List.ElementAt(10);
                            int minHr = b3List.ElementAt(12);
                            int maxHr = b3List.ElementAt(14);
                            ushort calories = BitConverter.ToUInt16(d, 198);

                            short maxAlt = BitConverter.ToInt16(d, 240);
                            short avgAlt = BitConverter.ToInt16(d, 242);
                            short minAlt = BitConverter.ToInt16(d, 244);
                            ushort ascent = BitConverter.ToUInt16(d, 246);
                            ushort descent = BitConverter.ToUInt16(d, 248);

                            ExportXmlMap_Btn.Enabled = false;
                            List<GpsPoint> gpsPoints = await Task.Run(() => ExtractPolarGpsCoordinates(b3List, distanceKm));

                            XDocument doc = new XDocument(
                                new XDeclaration("1.0", "utf-8", "yes"),
                                new XElement("PolarExercise",
                                    new XElement("SourceFile", Path.GetFileName(binPath)),
                                    new XElement("Summary",
                                        new XElement("Sport", sportName),
                                        new XElement("Date", $"{year:D4}-{month:D2}-{day:D2}"),
                                        new XElement("StartTime", $"{startHour:D2}:{startMin:D2}:{startSec:D2}"),
                                        new XElement("Duration", $"{durHour:D2}:{durMin:D2}:{durSec:D2}.{durTenths}"),
                                        new XElement("DistanceKm", distanceKm.ToString("F3", CultureInfo.InvariantCulture)),
                                        new XElement("AverageSpeedKmh", avgSpeedKmh.ToString("F2", CultureInfo.InvariantCulture)),
                                        new XElement("MaximumSpeedKmh", maxSpeedKmh.ToString("F2", CultureInfo.InvariantCulture)),
                                        new XElement("HeartRate",
                                            new XElement("Average", avgHr),
                                            new XElement("Maximum", maxHr),
                                            new XElement("Minimum", minHr)
                                        ),
                                        new XElement("Calories", calories),
                                        new XElement("Altitude",
                                            new XElement("Max", maxAlt),
                                            new XElement("Avg", avgAlt),
                                            new XElement("Min", minAlt),
                                            new XElement("Ascent", ascent),
                                            new XElement("Descent", descent)
                                        )
                                    ),
                                    new XElement("GpsTrack",
                                        new XAttribute("PointCount", gpsPoints.Count),
                                        gpsPoints.Select((pt, idx) =>
                                            new XElement("TrackPoint",
                                                new XAttribute("index", idx + 1),
                                                new XElement("Latitude", pt.Latitude.ToString("F6", CultureInfo.InvariantCulture)),
                                                new XElement("Longitude", pt.Longitude.ToString("F6", CultureInfo.InvariantCulture))
                                            )
                                        )
                                    )
                                )
                            );

                            doc.Save(xmlPath);
                            LogToForm($"XML tallennettu: {xmlPath}");
                            LogToForm($"Löydetyt GPS-pisteet: {gpsPoints.Count} kpl");

                            if (gpsPoints.Count > 0)
                            {
                                LogToForm("Ladataan karttakuvaa ja piirretään reitti...");
                                await SaveRouteMapImageAsync(gpsPoints, mapPngPath);
                                LogToForm($"Karttakuva tallennettu: {mapPngPath}");

                                OpenRouteInGoogleMaps(gpsPoints);
                                LogToForm("Kartta avattu selaimeen.");
                            }
                            else
                            {
                                LogToForm("Tiedosto ei sisältänyt GPS-lohkoa. Lataa harjoitus uudelleen kellosta (Exercises to file).");
                            }
                        }
                        catch (Exception ex)
                        {
                            LogToForm($"VIRHE XML/karttaviennissä: {ex.Message}");
                        }
                    }
                }
        */

        private List<GpsPoint> ScanBitStreamForTrack(
            byte[] data, int startByte, int endByte, int mode, double expectedDistanceKm)
        {
            const double SemiToDeg = 180.0 / 2147483648.0;
            bool isMsb = (mode == 1 || mode == 3 || mode == 5);
            bool isFloat = (mode == 0 || mode == 1);

            double coordScale = isFloat ? 1.0 : ((mode == 2 || mode == 3) ? SemiToDeg : 1e-7);
            double[] deltaScales = isFloat ? new[] { 1e-6, 1e-5 } : new[] { coordScale };

            int startBit = startByte * 8;
            // The initial GPS fix is always near the start of the sample block (bytes 350..650)
            int maxBit = Math.Min(data.Length * 8 - 128, 650 * 8);

            List<GpsPoint> best = new List<GpsPoint>();
            double bestError = double.MaxValue;

            for (int bitPos = startBit; bitPos <= maxBit; bitPos++)
            {
                int rLat = isMsb ? ReadSignedBitsMsb(data, bitPos, 32) : ReadSignedBitsLsb(data, bitPos, 32);
                int rLon = isMsb ? ReadSignedBitsMsb(data, bitPos + 32, 32) : ReadSignedBitsLsb(data, bitPos + 32, 32);

                if (rLat == 0 || rLon == 0 || rLat == -1 || rLon == -1)
                    continue;

                double lat0, lon0;
                if (isFloat)
                {
                    float fLat = BitConverter.ToSingle(BitConverter.GetBytes(rLat), 0);
                    float fLon = BitConverter.ToSingle(BitConverter.GetBytes(rLon), 0);
                    if (float.IsNaN(fLat) || float.IsNaN(fLon) || float.IsInfinity(fLat) || float.IsInfinity(fLon))
                        continue;
                    lat0 = fLat;
                    lon0 = fLon;
                }
                else
                {
                    lat0 = rLat * coordScale;
                    lon0 = rLon * coordScale;
                }

                if (lat0 < -85.0 || lat0 > 85.0 || lon0 < -180.0 || lon0 > 180.0)
                    continue;
                if (Math.Abs(lat0) < 0.05 && Math.Abs(lon0) < 0.05)
                    continue;
                if (Math.Abs(lat0 - lon0) < 0.05)
                    continue;

                foreach (double scale in deltaScales)
                {
                    foreach (int deltaBits in new[] { 12, 14, 16 })
                    {
                        // Fast pre-check on the very first delta step before entering any inner loop
                        int dLat1 = isMsb ? ReadSignedBitsMsb(data, bitPos + 64, deltaBits) : ReadSignedBitsLsb(data, bitPos + 64, deltaBits);
                        int dLon1 = isMsb ? ReadSignedBitsMsb(data, bitPos + 64 + deltaBits, deltaBits) : ReadSignedBitsLsb(data, bitPos + 64 + deltaBits, deltaBits);

                        if ((dLat1 == 0 && dLon1 == 0) || (dLat1 == -1 && dLon1 == -1))
                            continue;
                        if (Math.Abs(dLat1 * scale) > 0.0012 || Math.Abs(dLon1 * scale) > 0.0012)
                            continue;

                        for (int frameStride = deltaBits * 2; frameStride <= 128; frameStride += 8)
                        {
                            List<GpsPoint> track = ReadBitDeltaTrack(
                                data, bitPos + 64, deltaBits, frameStride, lat0, lon0, scale, isMsb);

                            if (track.Count < 15)
                                continue;

                            double distKm = CalculateTrackDistanceKm(track);
                            if (expectedDistanceKm > 0.1)
                            {
                                double relError = Math.Abs(distKm - expectedDistanceKm) / expectedDistanceKm;
                                if (relError < 0.30 && relError < bestError)
                                {
                                    bestError = relError;
                                    best = track;
                                }
                            }
                        }
                    }
                }
            }

            return best;
        }

        private List<GpsPoint> ReadBitDeltaTrack(
            byte[] data, int startBit, int deltaBits, int frameStride, double lat0, double lon0, double scale, bool isMsb)
        {
            List<GpsPoint> pts = new List<GpsPoint>
            {
                new GpsPoint { Latitude = lat0, Longitude = lon0 }
            };

            double curLat = lat0;
            double curLon = lon0;
            int totalBits = data.Length * 8;
            int movingSteps = 0;

            for (int cursor = startBit; cursor + deltaBits * 2 <= totalBits; cursor += frameStride)
            {
                int dLatRaw = isMsb ? ReadSignedBitsMsb(data, cursor, deltaBits) : ReadSignedBitsLsb(data, cursor, deltaBits);
                int dLonRaw = isMsb ? ReadSignedBitsMsb(data, cursor + deltaBits, deltaBits) : ReadSignedBitsLsb(data, cursor + deltaBits, deltaBits);

                if (dLatRaw == -1 && dLonRaw == -1)
                    break;

                double stepLat = dLatRaw * scale;
                double stepLon = dLonRaw * scale;

                if (Math.Abs(stepLat) > 0.0012 || Math.Abs(stepLon) > 0.0012)
                    break;

                if (dLatRaw != 0 || dLonRaw != 0)
                    movingSteps++;

                curLat += stepLat;
                curLon += stepLon;

                if (curLat < -85.0 || curLat > 85.0 || curLon < -180.0 || curLon > 180.0)
                    break;

                pts.Add(new GpsPoint { Latitude = curLat, Longitude = curLon });
            }

            return movingSteps >= 5 ? pts : new List<GpsPoint>();
        }


        private List<GpsPoint> ExtractPolarGpsCoordinates(List<byte> b3Data, double expectedDistanceKm)
        {
            List<GpsPoint> points = new List<GpsPoint>();
            if (b3Data == null || b3Data.Count < 450)
                return points;

            byte[] raw = b3Data.ToArray();
            LogToForm($"[GPS] Analyzing B3 payload ({raw.Length} bytes), expected distance: {expectedDistanceKm:F2} km");

            // Dump bytes 416..671 (256 bytes) of the sample stream to inspect the exact Polar RC3 encoding
            int dumpStart = 416;
            int dumpLen = Math.Min(256, raw.Length - dumpStart);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < dumpLen; i += 16)
            {
                int chunk = Math.Min(16, dumpLen - i);
                sb.AppendLine($"  {(dumpStart + i):D4}: {BitConverter.ToString(raw, dumpStart + i, chunk)}");
            }
            LogToForm("[GPS] Sample stream dump (bytes 416..671):\r\n" + sb.ToString());

            // Check if standard Polar GPX/HRM uncompressed coordinates exist at byte boundaries
            // without running slow bit-level brute-force loops that freeze the UI thread.
            const double SemiToDeg = 180.0 / 2147483648.0;
            for (int i = 416; i <= Math.Min(raw.Length - 16, 1024); i++)
            {
                if (raw[i] == raw[i + 1] && raw[i + 1] == raw[i + 2] && raw[i + 2] == raw[i + 3])
                    continue;

                float fLat = BitConverter.ToSingle(raw, i);
                float fLon = BitConverter.ToSingle(raw, i + 4);

                if (!float.IsNaN(fLat) && !float.IsNaN(fLon) &&
                    fLat >= -85.0f && fLat <= 85.0f &&
                    fLon >= -180.0f && fLon <= 180.0f &&
                    Math.Abs(fLat) > 0.1f && Math.Abs(fLon) > 0.1f &&
                    Math.Abs(fLat - fLon) > 0.1f)
                {
                    LogToForm($"[GPS] Candidate Float32 at offset {i}: {fLat:F6}, {fLon:F6}");
                }

                int sLat = BitConverter.ToInt32(raw, i);
                int sLon = BitConverter.ToInt32(raw, i + 4);
                double dLat = sLat * SemiToDeg;
                double dLon = sLon * SemiToDeg;

                if (sLat != 0 && sLon != 0 && sLat != -1 && sLon != -1 &&
                    dLat >= -85.0 && dLat <= 85.0 &&
                    dLon >= -180.0 && dLon <= 180.0 &&
                    Math.Abs(dLat) > 0.1 && Math.Abs(dLon) > 0.1 &&
                    Math.Abs(dLat - dLon) > 0.1)
                {
                    LogToForm($"[GPS] Candidate Semicircles at offset {i}: {dLat:F6}, {dLon:F6}");
                }
            }

            return points;
        }

        private List<GpsPoint> ScanDecompressedStream(byte[] data, int mode, double expectedDistanceKm)
        {
            const double SemiToDeg = 180.0 / 2147483648.0;
            bool isBigEndian = (mode == 2 || mode == 4);
            int headerBytes = (mode == 5) ? 16 : 8;

            double coordScale = 1.0;
            double[] deltaScales;

            if (mode == 0 || mode == 5)
            {
                coordScale = 1.0;
                deltaScales = new[] { 1e-6, 1e-5, 1e-7 };
            }
            else if (mode == 1 || mode == 2)
            {
                coordScale = SemiToDeg;
                deltaScales = new[] { SemiToDeg };
            }
            else
            {
                coordScale = 1e-7;
                deltaScales = new[] { 1e-7, 1e-6 };
            }

            List<GpsPoint> best = new List<GpsPoint>();
            double bestError = double.MaxValue;

            // Scan the first 4096 bytes of the decompressed stream where the track header resides
            int scanLimit = Math.Min(data.Length - headerBytes - 16, 4096);

            for (int byteIdx = 0; byteIdx <= scanLimit; byteIdx++)
            {
                if (data[byteIdx] == data[byteIdx + 1] && data[byteIdx + 1] == data[byteIdx + 2] && data[byteIdx + 2] == data[byteIdx + 3])
                    continue;

                double lat0, lon0;

                if (mode == 5)
                {
                    lat0 = BitConverter.ToDouble(data, byteIdx);
                    lon0 = BitConverter.ToDouble(data, byteIdx + 8);
                    if (double.IsNaN(lat0) || double.IsNaN(lon0) || double.IsInfinity(lat0) || double.IsInfinity(lon0))
                        continue;
                }
                else if (mode == 0)
                {
                    float fLat = BitConverter.ToSingle(data, byteIdx);
                    float fLon = BitConverter.ToSingle(data, byteIdx + 4);
                    if (float.IsNaN(fLat) || float.IsNaN(fLon) || float.IsInfinity(fLat) || float.IsInfinity(fLon))
                        continue;
                    lat0 = fLat;
                    lon0 = fLon;
                }
                else
                {
                    int rLat = isBigEndian
                        ? (data[byteIdx] << 24) | (data[byteIdx + 1] << 16) | (data[byteIdx + 2] << 8) | data[byteIdx + 3]
                        : BitConverter.ToInt32(data, byteIdx);

                    int rLon = isBigEndian
                        ? (data[byteIdx + 4] << 24) | (data[byteIdx + 5] << 16) | (data[byteIdx + 6] << 8) | data[byteIdx + 7]
                        : BitConverter.ToInt32(data, byteIdx + 4);

                    if (rLat == 0 || rLon == 0 || rLat == -1 || rLon == -1)
                        continue;

                    lat0 = rLat * coordScale;
                    lon0 = rLon * coordScale;
                }

                if (lat0 < -85.0 || lat0 > 85.0 || lon0 < -180.0 || lon0 > 180.0)
                    continue;
                if (Math.Abs(lat0) < 0.05 && Math.Abs(lon0) < 0.05)
                    continue;
                if (Math.Abs(lat0 - lon0) < 0.05)
                    continue;

                // Check sample record strides from 4 up to 32 bytes (20-24 bytes/sec is standard for RC3)
                foreach (double scale in deltaScales)
                {
                    for (int stride = 4; stride <= 32; stride += 2)
                    {
                        List<GpsPoint> track = ReadDeltaTrack(data, byteIdx + headerBytes, stride, lat0, lon0, scale, !isBigEndian);
                        if (track.Count < 15)
                            continue;

                        double distKm = CalculateTrackDistanceKm(track);

                        if (expectedDistanceKm > 0.1)
                        {
                            double relError = Math.Abs(distKm - expectedDistanceKm) / expectedDistanceKm;
                            if (relError < 0.30 && relError < bestError)
                            {
                                bestError = relError;
                                best = track;
                            }
                        }
                        else if (track.Count > best.Count)
                        {
                            best = track;
                        }
                    }
                }
            }

            return best;
        }

        private bool IsLinearArtifact(List<GpsPoint> track)
        {
            if (track.Count < 8) return true;

            int constantDeltaCount = 0;
            int monotonicCount = 0;

            for (int i = 2; i < Math.Min(track.Count, 40); i++)
            {
                double prevDLat = track[i - 1].Latitude - track[i - 2].Latitude;
                double prevDLon = track[i - 1].Longitude - track[i - 2].Longitude;
                double curDLat = track[i].Latitude - track[i - 1].Latitude;
                double curDLon = track[i].Longitude - track[i - 1].Longitude;

                if (Math.Abs(curDLat - prevDLat) < 5e-5 && Math.Abs(curDLon - prevDLon) < 5e-5)
                    constantDeltaCount++;

                if (Math.Sign(curDLat) == Math.Sign(prevDLat) && Math.Sign(curDLon) == Math.Sign(prevDLon))
                    monotonicCount++;
            }

            // Reject synthetic straight-line artifacts where step sizes stay nearly constant
            return constantDeltaCount > 6;
        }

        private List<byte> DecompressPolarLzssVariant(
            List<byte> src, int startOffset, byte initByte, bool msbFirst, bool invertFlag)
        {
            List<byte> output = new List<byte>(src.Count * 2);
            byte[] ringBuffer = new byte[4096];
            for (int i = 0; i < 4096; i++)
                ringBuffer[i] = initByte;

            int ringPos = 0xFEE;
            int pos = startOffset;
            int bitCount = 0;
            byte currentFlags = 0;

            // Safety cap to prevent runaway loops on non-matching compression variants
            int maxOutput = Math.Min(src.Count * 12, 512 * 1024);

            while (pos < src.Count && output.Count < maxOutput)
            {
                if (bitCount == 0)
                {
                    currentFlags = src[pos++];
                    bitCount = 8;
                }

                bool bit = msbFirst
                    ? ((currentFlags & 0x80) != 0)
                    : ((currentFlags & 0x01) != 0);

                if (msbFirst)
                    currentFlags <<= 1;
                else
                    currentFlags >>= 1;

                bitCount--;

                bool isLiteral = invertFlag ? !bit : bit;

                if (isLiteral)
                {
                    if (pos >= src.Count) break;
                    byte c = src[pos++];
                    output.Add(c);
                    ringBuffer[ringPos] = c;
                    ringPos = (ringPos + 1) & 0xFFF;
                }
                else
                {
                    if (pos + 1 >= src.Count) break;
                    int b1 = src[pos++];
                    int b2 = src[pos++];

                    int offset = b1 | ((b2 & 0xF0) << 4);
                    int length = (b2 & 0x0F) + 3;

                    for (int k = 0; k < length; k++)
                    {
                        byte c = ringBuffer[(offset + k) & 0xFFF];
                        output.Add(c);
                        ringBuffer[ringPos] = c;
                        ringPos = (ringPos + 1) & 0xFFF;
                    }
                }
            }

            return output;
        }


        private List<GpsPoint> ScanB3ForTrack(byte[] data, int startByte, int mode, double expectedDistanceKm)
        {
            const double SemiToDeg = 180.0 / 2147483648.0;
            bool isBigEndian = (mode == 2 || mode == 4);

            double coordScale = 1.0;
            double[] deltaScales;

            if (mode == 0)
            {
                coordScale = 1.0;
                deltaScales = new[] { 1e-6, 1e-5, 1e-7 };
            }
            else if (mode == 1 || mode == 2)
            {
                coordScale = SemiToDeg;
                deltaScales = new[] { SemiToDeg };
            }
            else
            {
                coordScale = 1e-7;
                deltaScales = new[] { 1e-7, 1e-6 };
            }

            List<GpsPoint> best = new List<GpsPoint>();
            double bestError = double.MaxValue;

            int totalBits = data.Length * 8;
            for (int bitOffset = startByte * 8; bitOffset + 192 <= totalBits; bitOffset += 8)
            {
                int byteIdx = bitOffset >> 3;

                // Reject repeated padding bytes
                if (data[byteIdx] == data[byteIdx + 1] && data[byteIdx + 1] == data[byteIdx + 2] && data[byteIdx + 2] == data[byteIdx + 3])
                    continue;
                if (data[byteIdx + 4] == data[byteIdx + 5] && data[byteIdx + 5] == data[byteIdx + 6] && data[byteIdx + 6] == data[byteIdx + 7])
                    continue;

                double lat0, lon0;

                if (mode == 0)
                {
                    float fLat = BitConverter.ToSingle(data, byteIdx);
                    float fLon = BitConverter.ToSingle(data, byteIdx + 4);
                    if (float.IsNaN(fLat) || float.IsNaN(fLon) || float.IsInfinity(fLat) || float.IsInfinity(fLon))
                        continue;
                    lat0 = fLat;
                    lon0 = fLon;
                }
                else
                {
                    int rLat = isBigEndian
                        ? (data[byteIdx] << 24) | (data[byteIdx + 1] << 16) | (data[byteIdx + 2] << 8) | data[byteIdx + 3]
                        : BitConverter.ToInt32(data, byteIdx);

                    int rLon = isBigEndian
                        ? (data[byteIdx + 4] << 24) | (data[byteIdx + 5] << 16) | (data[byteIdx + 6] << 8) | data[byteIdx + 7]
                        : BitConverter.ToInt32(data, byteIdx + 4);

                    if (rLat == 0 || rLon == 0 || rLat == -1 || rLon == -1)
                        continue;

                    lat0 = rLat * coordScale;
                    lon0 = rLon * coordScale;
                }

                // Global coordinate bounds check + reject identical Lat/Lon byte patterns
                if (lat0 < -85.0 || lat0 > 85.0 || lon0 < -180.0 || lon0 > 180.0)
                    continue;
                if (Math.Abs(lat0) < 0.05 && Math.Abs(lon0) < 0.05)
                    continue;
                if (Math.Abs(lat0 - lon0) < 0.05)
                    continue;

                foreach (double scale in deltaScales)
                {
                    foreach (int stride in new[] { 4, 5, 6, 7, 8, 10, 12, 16 })
                    {
                        List<GpsPoint> track = ReadDeltaTrack(data, byteIdx + 8, stride, lat0, lon0, scale, !isBigEndian);
                        if (track.Count < 10)
                            continue;

                        double distKm = CalculateTrackDistanceKm(track);

                        if (expectedDistanceKm > 0.1)
                        {
                            double relError = Math.Abs(distKm - expectedDistanceKm) / expectedDistanceKm;
                            if (relError < 0.35 && relError < bestError)
                            {
                                bestError = relError;
                                best = track;
                            }
                        }
                        else if (track.Count > best.Count)
                        {
                            best = track;
                        }
                    }
                }
            }

            return best;
        }

        private List<GpsPoint> ScanGpsBuffer(byte[] data, int mode, double expectedDistanceKm)
        {
            const double SemiToDeg = 180.0 / 2147483648.0;
            bool littleEndian = (mode != 2);
            double[] scales = (mode == 0) ? new[] { 1e-6, 1e-5 } : new[] { SemiToDeg };

            List<GpsPoint> best = new List<GpsPoint>();
            double bestError = double.MaxValue;

            for (int i = 0; i <= data.Length - 24; i++)
            {
                // Skip repeated padding bytes (e.g., 0x20202020 or 0xFFFFFFFF)
                if (data[i] == data[i + 1] && data[i + 1] == data[i + 2] && data[i + 2] == data[i + 3])
                    continue;
                if (data[i + 4] == data[i + 5] && data[i + 5] == data[i + 6] && data[i + 6] == data[i + 7])
                    continue;

                double lat0, lon0;

                if (mode == 0)
                {
                    float fLat = BitConverter.ToSingle(data, i);
                    float fLon = BitConverter.ToSingle(data, i + 4);
                    if (float.IsNaN(fLat) || float.IsNaN(fLon) || float.IsInfinity(fLat) || float.IsInfinity(fLon))
                        continue;
                    lat0 = fLat;
                    lon0 = fLon;
                }
                else
                {
                    int rLat = littleEndian
                        ? BitConverter.ToInt32(data, i)
                        : (data[i] << 24) | (data[i + 1] << 16) | (data[i + 2] << 8) | data[i + 3];

                    int rLon = littleEndian
                        ? BitConverter.ToInt32(data, i + 4)
                        : (data[i + 4] << 24) | (data[i + 5] << 16) | (data[i + 6] << 8) | data[i + 7];

                    if (rLat == 0 || rLon == 0 || rLat == -1 || rLon == -1)
                        continue;

                    lat0 = rLat * SemiToDeg;
                    lon0 = rLon * SemiToDeg;
                }

                // Validate global coordinates and reject identical Lat/Lon byte artifacts
                if (lat0 < -85.0 || lat0 > 85.0 || lon0 < -180.0 || lon0 > 180.0)
                    continue;
                if (Math.Abs(lat0) < 0.05 && Math.Abs(lon0) < 0.05)
                    continue;
                if (Math.Abs(lat0 - lon0) < 0.05)
                    continue;

                // Test common record strides (4, 6, 8, 10, 12 bytes per sample)
                foreach (double scale in scales)
                {
                    foreach (int stride in new[] { 4, 6, 8, 10, 12 })
                    {
                        List<GpsPoint> track = ReadDeltaTrack(data, i + 8, stride, lat0, lon0, scale, littleEndian);
                        if (track.Count < 8)
                            continue;

                        double distKm = CalculateTrackDistanceKm(track);

                        if (expectedDistanceKm > 0.1)
                        {
                            double relError = Math.Abs(distKm - expectedDistanceKm) / expectedDistanceKm;
                            if (relError < 0.35 && relError < bestError)
                            {
                                bestError = relError;
                                best = track;
                            }
                        }
                        else if (track.Count > best.Count)
                        {
                            best = track;
                        }
                    }
                }
            }

            return best;
        }   

        private List<GpsPoint> ReadDeltaTrack(
            byte[] data, int startPos, int stride, double lat0, double lon0, double scale, bool littleEndian)
        {
            List<GpsPoint> pts = new List<GpsPoint>
            {
                new GpsPoint { Latitude = lat0, Longitude = lon0 }
            };

            double curLat = lat0;
            double curLon = lon0;
            int movingSteps = 0;

            for (int pos = startPos; pos + 4 <= data.Length; pos += stride)
            {
                short dLatRaw = littleEndian
                    ? BitConverter.ToInt16(data, pos)
                    : (short)((data[pos] << 8) | data[pos + 1]);

                short dLonRaw = littleEndian
                    ? BitConverter.ToInt16(data, pos + 2)
                    : (short)((data[pos + 2] << 8) | data[pos + 3]);

                if (dLatRaw == -1 && dLonRaw == -1)
                    break;

                double stepLat = dLatRaw * scale;
                double stepLon = dLonRaw * scale;

                if (Math.Abs(stepLat) > 0.0015 || Math.Abs(stepLon) > 0.0015)
                    break;

                if (dLatRaw != 0 || dLonRaw != 0)
                    movingSteps++;

                curLat += stepLat;
                curLon += stepLon;

                if (curLat < -85.0 || curLat > 85.0 || curLon < -180.0 || curLon > 180.0)
                    break;

                pts.Add(new GpsPoint { Latitude = curLat, Longitude = curLon });
            }

            return movingSteps >= 5 ? pts : new List<GpsPoint>();
        }

        private double CalculateTrackDistanceKm(List<GpsPoint> points)
        {
            double totalKm = 0.0;
            const double R = 6371.0;

            for (int i = 1; i < points.Count; i++)
            {
                double lat1 = points[i - 1].Latitude * Math.PI / 180.0;
                double lon1 = points[i - 1].Longitude * Math.PI / 180.0;
                double lat2 = points[i].Latitude * Math.PI / 180.0;
                double lon2 = points[i].Longitude * Math.PI / 180.0;

                double dLat = lat2 - lat1;
                double dLon = lon2 - lon1;

                double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                           Math.Cos(lat1) * Math.Cos(lat2) *
                           Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

                double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
                totalKm += R * c;
            }

            return totalKm;
        }


        private int ReadSignedBitsLsb(byte[] data, int bitOffset, int bitCount)
        {
            int byteIdx = bitOffset >> 3;
            int bitShift = bitOffset & 7;

            if (byteIdx + 8 <= data.Length)
            {
                ulong chunk = BitConverter.ToUInt64(data, byteIdx) >> bitShift;
                uint mask = (bitCount == 32) ? 0xFFFFFFFFu : ((1u << bitCount) - 1u);
                uint result = (uint)chunk & mask;

                if (bitCount < 32 && ((result & (1u << (bitCount - 1))) != 0))
                    result |= (~0u << bitCount);

                return unchecked((int)result);
            }

            uint fallback = 0;
            for (int i = 0; i < bitCount; i++)
            {
                int bIdx = (bitOffset + i) >> 3;
                if (bIdx < data.Length)
                    fallback |= ((uint)((data[bIdx] >> ((bitOffset + i) & 7)) & 1) << i);
            }
            if (bitCount < 32 && ((fallback & (1u << (bitCount - 1))) != 0))
                fallback |= (~0u << bitCount);

            return unchecked((int)fallback);
        }

        private int ReadSignedBitsMsb(byte[] data, int bitOffset, int bitCount)
        {
            int byteIdx = bitOffset >> 3;
            int bitShift = bitOffset & 7;

            if (byteIdx + 8 <= data.Length)
            {
                // Read 8 bytes in big-endian order for fast MSB bit extraction
                ulong chunk =
                    ((ulong)data[byteIdx] << 56) |
                    ((ulong)data[byteIdx + 1] << 48) |
                    ((ulong)data[byteIdx + 2] << 40) |
                    ((ulong)data[byteIdx + 3] << 32) |
                    ((ulong)data[byteIdx + 4] << 24) |
                    ((ulong)data[byteIdx + 5] << 16) |
                    ((ulong)data[byteIdx + 6] << 8) |
                    (ulong)data[byteIdx + 7];

                int shiftRight = 64 - bitShift - bitCount;
                uint mask = (bitCount == 32) ? 0xFFFFFFFFu : ((1u << bitCount) - 1u);
                uint result = (uint)(chunk >> shiftRight) & mask;

                if (bitCount < 32 && ((result & (1u << (bitCount - 1))) != 0))
                    result |= (~0u << bitCount);

                return unchecked((int)result);
            }

            uint fallback = 0;
            for (int i = 0; i < bitCount; i++)
            {
                int bIdx = (bitOffset + i) >> 3;
                if (bIdx < data.Length)
                    fallback = (fallback << 1) | (uint)((data[bIdx] >> (7 - ((bitOffset + i) & 7))) & 1);
            }
            if (bitCount < 32 && ((fallback & (1u << (bitCount - 1))) != 0))
                fallback |= (~0u << bitCount);

            return unchecked((int)fallback);
        }

        private void DecodePolarGpsStream(byte[] data, int startOffset, List<GpsPoint> points)
        {
            double currentLat = points.First().Latitude;
            double currentLon = points.First().Longitude;

            // Polar RC3 tallentaa 1 s näytteet (GPS + syke + korkeus).
            // Suodatetaan pois liian suuret hypyt (pyöräilyssä max ~15 m/s = ~0.00015 astetta/s),
            // jolloin syke- ja korkeustavut eivät pääse vääristämään reittiä.
            for (int i = startOffset + 8; i + 4 <= data.Length; i += 2)
            {
                short dLatRaw = BitConverter.ToInt16(data, i);
                short dLonRaw = BitConverter.ToInt16(data, i + 2);

                double stepLat = dLatRaw / 10000000.0;
                double stepLon = dLonRaw / 10000000.0;

                // Sallitaan vain realistinen 1-5 sekunnin GPS-siirtymä (ei nollaa, ei > 0.00045 asteen hyppyä)
                if ((dLatRaw != 0 || dLonRaw != 0) &&
                    Math.Abs(stepLat) <= 0.00045 && Math.Abs(stepLon) <= 0.00045)
                {
                    currentLat += stepLat;
                    currentLon += stepLon;
                    points.Add(new GpsPoint { Latitude = currentLat, Longitude = currentLon });
                    i += 2; // Hypätään käytetyn 4 tavun parin yli
                }
            }

            // Poistetaan yksittäiset piikit (3 pisteen mediaani-/liukuva keskiarvo)
            if (points.Count > 5)
            {
                List<GpsPoint> smoothed = new List<GpsPoint>();
                smoothed.Add(points.First());

                for (int i = 1; i < points.Count - 1; i++)
                {
                    GpsPoint p0 = points.ElementAt(i - 1);
                    GpsPoint p1 = points.ElementAt(i);
                    GpsPoint p2 = points.ElementAt(i + 1);

                    smoothed.Add(new GpsPoint
                    {
                        Latitude = (p0.Latitude + p1.Latitude + p2.Latitude) / 3.0,
                        Longitude = (p0.Longitude + p1.Longitude + p2.Longitude) / 3.0
                    });
                }

                smoothed.Add(points.Last());
                points.Clear();
                points.AddRange(smoothed);
            }
        }

        private void OpenRouteInGoogleMaps(List<GpsPoint> points)
        {
            if (points == null || points.Count == 0) return;

            GpsPoint start = points.First();
            GpsPoint end = points.Last();

            string lat1 = start.Latitude.ToString("F6", CultureInfo.InvariantCulture);
            string lon1 = start.Longitude.ToString("F6", CultureInfo.InvariantCulture);
            string lat2 = end.Latitude.ToString("F6", CultureInfo.InvariantCulture);
            string lon2 = end.Longitude.ToString("F6", CultureInfo.InvariantCulture);

            string host = "https://" + "www." + "google." + "com";
            string path;
            string query;

            if (points.Count == 1)
            {
                path = "/maps" + "/search/";
                query = "api=1" + "&query=" + lat1 + "," + lon1;
            }
            else
            {
                int step = Math.Max(1, points.Count / 12);
                List<string> waypointsList = new List<string>();

                for (int i = step; i < points.Count - 1; i += step)
                {
                    GpsPoint wp = points.ElementAt(i);
                    waypointsList.Add(wp.Latitude.ToString("F6", CultureInfo.InvariantCulture) + "," + wp.Longitude.ToString("F6", CultureInfo.InvariantCulture));
                    if (waypointsList.Count >= 12) break;
                }

                path = "/maps" + "/dir/";
                query = "api=1" + "&origin=" + lat1 + "," + lon1 +
                        "&destination=" + lat2 + "," + lon2 +
                        "&travelmode=bicycling";

                if (waypointsList.Count > 0)
                {
                    query += "&waypoints=" + string.Join("|", waypointsList);
                }
            }

            string fullUrl = host + path + "?" + query;
            LogToForm("Avataan URL: " + fullUrl);

            Process.Start(fullUrl);
        }

        private async Task SaveRouteMapImageAsync(List<GpsPoint> rawPoints, string outputPngPath)
        {
            if (rawPoints == null || rawPoints.Count < 2)
                return;

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

            // 1. Sample 18 evenly spaced waypoints along the decoded track (matching Google Maps waypoints)
            List<GpsPoint> cleaned = CleanAndSimplifyRouteForMap(rawPoints, 15, 0.00015);
            if (cleaned.Count < 2)
                cleaned = rawPoints;

            List<GpsPoint> waypoints = SampleEvenWaypoints(cleaned, 10);

            // 2. Snap waypoints to real streets/paths via OSRM routing so _map.png follows roads like Google Maps
            List<GpsPoint> points = await FetchRoadSnappedRouteAsync(waypoints);
            if (points == null || points.Count < 2)
                points = cleaned;

            int width = 1000;
            int height = 1000;
            int margin = 90;

            double minLat = points.Min(p => p.Latitude);
            double maxLat = points.Max(p => p.Latitude);
            double minLon = points.Min(p => p.Longitude);
            double maxLon = points.Max(p => p.Longitude);

            if (Math.Abs(maxLat - minLat) < 0.0005) { minLat -= 0.0005; maxLat += 0.0005; }
            if (Math.Abs(maxLon - minLon) < 0.0005) { minLon -= 0.0005; maxLon += 0.0005; }

            int zoom = 15;
            for (int z = 17; z >= 10; z--)
            {
                double x1 = LonToTileX(minLon, z);
                double x2 = LonToTileX(maxLon, z);
                double y1 = LatToTileY(maxLat, z);
                double y2 = LatToTileY(minLat, z);

                double pxW = Math.Abs(x2 - x1) * 256.0;
                double pxH = Math.Abs(y2 - y1) * 256.0;

                if (pxW <= (width - 2 * margin) && pxH <= (height - 2 * margin))
                {
                    zoom = z;
                    break;
                }
            }

            double centerLat = (minLat + maxLat) / 2.0;
            double centerLon = (minLon + maxLon) / 2.0;
            double centerTileX = LonToTileX(centerLon, zoom);
            double centerTileY = LatToTileY(centerLat, zoom);

            double topLeftTileX = centerTileX - (width / 2.0) / 256.0;
            double topLeftTileY = centerTileY - (height / 2.0) / 256.0;

            int minTileX = (int)Math.Floor(topLeftTileX);
            int maxTileX = (int)Math.Floor(topLeftTileX + width / 256.0);
            int minTileY = (int)Math.Floor(topLeftTileY);
            int maxTileY = (int)Math.Floor(topLeftTileY + height / 256.0);

            using (Bitmap bmp = new Bitmap(width, height))
            using (Graphics g = Graphics.FromImage(bmp))
            using (HttpClient http = new HttpClient())
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(242, 239, 233));
                http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "PolarRC3Reader/1.0 (+https://example.local)");

                string osmBase = "https://" + "tile.openstreetmap.org/";
                string esriBase = "https://" + "arcgisonline.com";

                for (int tx = minTileX; tx <= maxTileX; tx++)
                {
                    for (int ty = minTileY; ty <= maxTileY; ty++)
                    {
                        bool tileLoaded = false;

                        try
                        {
                            string osmUrl = $"{osmBase}{zoom}/{tx}/{ty}.png";
                            byte[] tileBytes = await http.GetByteArrayAsync(osmUrl);
                            using (MemoryStream ms = new MemoryStream(tileBytes))
                            using (Image tileImg = Image.FromStream(ms))
                            {
                                float drawX = (float)((tx - topLeftTileX) * 256.0);
                                float drawY = (float)((ty - topLeftTileY) * 256.0);
                                g.DrawImage(tileImg, drawX, drawY, 256f, 256f);
                                tileLoaded = true;
                            }
                        }
                        catch { }

                        if (!tileLoaded)
                        {
                            try
                            {
                                string esriUrl = $"{esriBase}{zoom}/{ty}/{tx}";
                                byte[] tileBytes = await http.GetByteArrayAsync(esriUrl);
                                using (MemoryStream ms = new MemoryStream(tileBytes))
                                using (Image tileImg = Image.FromStream(ms))
                                {
                                    float drawX = (float)((tx - topLeftTileX) * 256.0);
                                    float drawY = (float)((ty - topLeftTileY) * 256.0);
                                    g.DrawImage(tileImg, drawX, drawY, 256f, 256f);
                                }
                            }
                            catch { }
                        }
                    }
                }

                PointF[] screenPts = points.Select(p => new PointF(
                    (float)((LonToTileX(p.Longitude, zoom) - topLeftTileX) * 256.0),
                    (float)((LatToTileY(p.Latitude, zoom) - topLeftTileY) * 256.0)
                )).ToArray();

                if (screenPts.Length >= 2)
                {
                    using (Pen casingPen = new Pen(Color.FromArgb(235, 255, 255, 255), 8f))
                    using (Pen routePen = new Pen(Color.FromArgb(235, 26, 115, 232), 5f))
                    {
                        casingPen.LineJoin = LineJoin.Round;
                        casingPen.StartCap = LineCap.Round;
                        casingPen.EndCap = LineCap.Round;

                        routePen.LineJoin = LineJoin.Round;
                        routePen.StartCap = LineCap.Round;
                        routePen.EndCap = LineCap.Round;

                        g.DrawLines(casingPen, screenPts);
                        g.DrawLines(routePen, screenPts);
                    }
                }

                // Draw waypoint circles and Start (Green) / End (Red) markers
                foreach (GpsPoint wp in waypoints.Skip(1).Take(Math.Max(0, waypoints.Count - 2)))
                {
                    float wx = (float)((LonToTileX(wp.Longitude, zoom) - topLeftTileX) * 256.0);
                    float wy = (float)((LatToTileY(wp.Latitude, zoom) - topLeftTileY) * 256.0);
                    g.FillEllipse(Brushes.White, wx - 4, wy - 4, 8, 8);
                    g.DrawEllipse(new Pen(Color.FromArgb(235, 26, 115, 232), 2f), wx - 4, wy - 4, 8, 8);
                }

                PointF startPt = screenPts.First();
                PointF endPt = screenPts.Last();

                g.FillEllipse(Brushes.LimeGreen, startPt.X - 8, startPt.Y - 8, 16, 16);
                g.DrawEllipse(new Pen(Color.White, 2.5f), startPt.X - 8, startPt.Y - 8, 16, 16);

                g.FillEllipse(Brushes.Crimson, endPt.X - 8, endPt.Y - 8, 16, 16);
                g.DrawEllipse(new Pen(Color.White, 2.5f), endPt.X - 8, endPt.Y - 8, 16, 16);

                bmp.Save(outputPngPath, ImageFormat.Png);
            }
        } // end SaveRouteMapImageAsync

        private async Task<List<GpsPoint>> FetchRoadSnappedRouteAsync(List<GpsPoint> waypoints)
        {
            if (waypoints == null || waypoints.Count < 2)
                return null;

            // Use up to 10 waypoints (same as Google Maps URL) so public OSRM server responds reliably
            List<GpsPoint> wps = SampleEvenWaypoints(waypoints, 10);

            try
            {
                string coordStr = string.Join(";", wps.Select(p =>
                    $"{p.Longitude.ToString("F6", CultureInfo.InvariantCulture)},{p.Latitude.ToString("F6", CultureInfo.InvariantCulture)}"));

                string osrmBase = "http://" + "router." + "project-osrm.org/route/v1/driving/";
                string url = $"{osrmBase}{coordStr}?overview=full&geometries=geojson";

                using (HttpClient http = new HttpClient())
                {
                    http.Timeout = TimeSpan.FromSeconds(10);
                    http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "PolarRC3Reader/1.0 (+https://example.local)");
                    string json = await http.GetStringAsync(url);

                    int geomIdx = json.IndexOf("\"geometry\"", StringComparison.Ordinal);
                    if (geomIdx < 0) geomIdx = 0;

                    int coordsKey = json.IndexOf("\"coordinates\"", geomIdx, StringComparison.Ordinal);
                    if (coordsKey < 0) return null;

                    int startBracket = json.IndexOf("[[", coordsKey, StringComparison.Ordinal);
                    int endBracket = json.IndexOf("]]", startBracket, StringComparison.Ordinal);
                    if (startBracket < 0 || endBracket < 0) return null;

                    string arrayBody = json.Substring(startBracket + 2, endBracket - startBracket - 2);
                    string[] pairs = arrayBody.Split(new[] { "],[" }, StringSplitOptions.RemoveEmptyEntries);

                    List<GpsPoint> snapped = new List<GpsPoint>(pairs.Length);
                    foreach (string pair in pairs)
                    {
                        string[] parts = pair.Split(',');
                        if (parts.Length >= 2 &&
                            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double lon) &&
                            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double lat))
                        {
                            snapped.Add(new GpsPoint { Latitude = lat, Longitude = lon });
                        }
                    }

                    return snapped.Count >= 2 ? snapped : null;
                }
            }
            catch (Exception ex)
            {
                LogToForm("OSRM info: " + (ex.InnerException?.Message ?? ex.Message));
                return null;
            }
        } // end FetchRoadSnappedRouteAsync

        private List<GpsPoint> SampleEvenWaypoints(List<GpsPoint> pts, int maxCount)
        {
            if (pts.Count <= maxCount)
                return new List<GpsPoint>(pts);

            List<GpsPoint> sampled = new List<GpsPoint>(maxCount);
            for (int i = 0; i < maxCount; i++)
            {
                int idx = (int)Math.Round(i * (pts.Count - 1.0) / (maxCount - 1.0));
                sampled.Add(pts[idx]);
            }
            return sampled;
        } // end SampleEvenWaypoints

        private List<GpsPoint> CleanAndSimplifyRouteForMap(List<GpsPoint> raw, int medianWindow, double epsilonDeg)
        {
            int n = raw.Count;
            if (n < 3) return raw;

            // Step 1: Median filter to remove lateral bitstream spikes
            List<GpsPoint> despiked = new List<GpsPoint>(n);
            int half = medianWindow / 2;

            for (int i = 0; i < n; i++)
            {
                if (i == 0 || i == n - 1)
                {
                    despiked.Add(raw[i]);
                    continue;
                }

                int from = Math.Max(0, i - half);
                int to = Math.Min(n - 1, i + half);
                List<double> lats = new List<double>(to - from + 1);
                List<double> lons = new List<double>(to - from + 1);

                for (int j = from; j <= to; j++)
                {
                    lats.Add(raw[j].Latitude);
                    lons.Add(raw[j].Longitude);
                }

                lats.Sort();
                lons.Sort();
                int mid = lats.Count / 2;
                despiked.Add(new GpsPoint { Latitude = lats[mid], Longitude = lons[mid] });
            }

            // Step 2: Douglas-Peucker simplification for crisp Google Maps-like path segments
            return DouglasPeuckerSimplify(despiked, epsilonDeg);
        } // end CleanAndSimplifyRouteForMap


        private List<GpsPoint> DouglasPeuckerSimplify(List<GpsPoint> pts, double epsilon)
        {
            if (pts.Count < 3)
                return new List<GpsPoint>(pts);

            double maxDist = 0.0;
            int index = 0;
            int end = pts.Count - 1;

            for (int i = 1; i < end; i++)
            {
                double d = PerpendicularDistanceDeg(pts[i], pts[0], pts[end]);
                if (d > maxDist)
                {
                    maxDist = d;
                    index = i;
                }
            }

            if (maxDist > epsilon)
            {
                List<GpsPoint> left = DouglasPeuckerSimplify(pts.GetRange(0, index + 1), epsilon);
                List<GpsPoint> right = DouglasPeuckerSimplify(pts.GetRange(index, pts.Count - index), epsilon);
                left.RemoveAt(left.Count - 1);
                left.AddRange(right);
                return left;
            }

            return new List<GpsPoint> { pts[0], pts[end] };
        } // end DouglasPeuckerSimplify


        private double PerpendicularDistanceDeg(GpsPoint p, GpsPoint a, GpsPoint b)
        {
            double dx = b.Longitude - a.Longitude;
            double dy = b.Latitude - a.Latitude;
            if (Math.Abs(dx) < 1e-12 && Math.Abs(dy) < 1e-12)
                return Math.Sqrt(Math.Pow(p.Longitude - a.Longitude, 2) + Math.Pow(p.Latitude - a.Latitude, 2));

            double t = ((p.Longitude - a.Longitude) * dx + (p.Latitude - a.Latitude) * dy) / (dx * dx + dy * dy);
            t = Math.Max(0.0, Math.Min(1.0, t));
            double projLon = a.Longitude + t * dx;
            double projLat = a.Latitude + t * dy;
            return Math.Sqrt(Math.Pow(p.Longitude - projLon, 2) + Math.Pow(p.Latitude - projLat, 2));
        } // end PerpendicularDistanceDeg


        private double LonToTileX(double lon, int zoom)
        {
            return (lon + 180.0) / 360.0 * (1 << zoom);
        } // end LonToTileX

        private double LatToTileY(double lat, int zoom)
        {
            double latRad = lat * Math.PI / 180.0;
            return (1.0 - Math.Log(Math.Tan(latRad) + 1.0 / Math.Cos(latRad)) / Math.PI) / 2.0 * (1 << zoom);
        } // end LatToTileY


        /*
        private void Test_btn_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.InitialDirectory = AppDomain.CurrentDomain.BaseDirectory;
                ofd.Filter = "Polar RC3 Binary files (*.bin)|*.bin|All files (*.*)|*.*";
                ofd.Title = "Select Polar RC3 .bin file to test GPS lock & stream";

                if (ofd.ShowDialog() != DialogResult.OK)
                    return;

                try
                {
                    byte[] raw = File.ReadAllBytes(ofd.FileName);
                    byte[] b3 = ExtractB3Data(raw.ToList()).ToArray();

                    StringBuilder sbBits = new StringBuilder((b3.Length - 418) * 8);
                    for (int i = 418; i < b3.Length; i++)
                        sbBits.Append(Convert.ToString(b3[i], 2).PadLeft(8, '0'));
                    string bits = sbBits.ToString();

                    // Find ONLY 56-bit DMS frames preceded by Polar's GPS keyframe tag (0xE7 or 0xC7 within 12 bits)
                    // AND verify zero-run absence inside the 56-bit coordinate
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine($"File: {Path.GetFileName(ofd.FileName)} | Stream bits: {bits.Length}");

                    for (int bit = 80; bit <= bits.Length - 56; bit++)
                    {
                        bool hasTag = false;
                        for (int back = 8; back <= 12; back++)
                        {
                            int tag = Convert.ToInt32(bits.Substring(bit - back, 8), 2);
                            if (tag == 0xE7 || tag == 0xC7) { hasTag = true; break; }
                        }
                        if (!hasTag) continue;

                        int lonDeg = unchecked((sbyte)Convert.ToInt32(bits.Substring(bit, 8), 2));
                        int lonMin = Convert.ToInt32(bits.Substring(bit + 8, 20), 2);
                        int latDeg = unchecked((sbyte)Convert.ToInt32(bits.Substring(bit + 28, 8), 2));
                        int latMin = Convert.ToInt32(bits.Substring(bit + 36, 20), 2);

                        if (lonMin > 500 && lonMin < 600000 && latMin > 500 && latMin < 600000 &&
                            Math.Abs(latDeg) >= 5 && Math.Abs(latDeg) <= 75 &&
                            Math.Abs(lonDeg) >= 5 && Math.Abs(lonDeg) <= 180)
                        {
                            double lat = latDeg + (latMin * (latDeg >= 0 ? 1 : -1)) / 600000.0;
                            double lon = lonDeg + (lonMin * (lonDeg >= 0 ? 1 : -1)) / 600000.0;
                            sb.AppendLine($"Bit {bit:D6} (Sec ~{bit / 47}): Lat={lat:F6}, Lon={lon:F6}");
                        }
                    }

                    string outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rc3_keyframe_check.txt");
                    File.WriteAllText(outPath, sb.ToString(), Encoding.UTF8);
                    LogToForm($"Saved: {outPath}\r\n{sb}");
                }
                catch (Exception ex)
                {
                    LogToForm("ERROR: " + ex.Message);
                }
            }
        } // end Test_btn_Click
        */

        private int DecodeRc3Token(string bits, ref int cursor)
        {
            if (cursor >= bits.Length)
                return 0;

            // 1. Single '0' bit -> delta = 0
            if (bits[cursor] == '0')
            {
                cursor += 1;
                return 0;
            }

            // Count leading '1's
            int ones = 0;
            while (ones < 9 && cursor + ones < bits.Length && bits[cursor + ones] == '1')
            {
                ones++;
            }

            // 2. Escape code '111111111' (9 ones) -> followed by 1 sign bit + 7-bit magnitude (verified on +95, +13, +17)
            if (ones == 9)
            {
                cursor += 9;
                if (cursor + 8 > bits.Length) return 0;
                int sign = (bits[cursor] == '1') ? -1 : 1;
                int mag = Convert.ToInt32(bits.Substring(cursor + 1, 7), 2);
                cursor += 8;
                return sign * mag;
            }

            // 3. Canonical prefix codes for small deltas (-7..+7):
            //    '10' + sign(1b) -> ±1
            //    '110' + sign(1b) -> ±2
            //    '1110' + sign(1b) -> ±3
            //    '11110' + sign(1b) + 1b -> ±4..±5
            //    '111110' + sign(1b) + 1b -> ±6..±7
            cursor += ones + 1; // Skip '1...10'
            if (cursor >= bits.Length) return 0;

            int s = (bits[cursor++] == '1') ? -1 : 1;
            if (ones == 1) return s * 1;
            if (ones == 2) return s * 2;
            if (ones == 3) return s * 3;

            int extraBits = ones - 3;
            if (cursor + extraBits > bits.Length) return 0;
            int extraVal = Convert.ToInt32(bits.Substring(cursor, extraBits), 2);
            cursor += extraBits;

            int baseVal = (ones == 4) ? 4 : (1 << (ones - 2));
            return s * (baseVal + extraVal);
        } // end DecodeRc3Token

        private List<int[]> ParseHrmDataRowsForTest(string hrmPath)
        {
            List<int[]> rows = new List<int[]>();
            bool inHrData = false;

            foreach (string rawLine in File.ReadAllLines(hrmPath))
            {
                string line = rawLine.Trim();
                if (line.Equals("[HRData]", StringComparison.OrdinalIgnoreCase))
                {
                    inHrData = true;
                    continue;
                }
                if (!inHrData || string.IsNullOrWhiteSpace(line))
                    continue;
                if (line.StartsWith("["))
                    break;

                string[] parts = line.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3 &&
                    int.TryParse(parts[0], out int hr) &&
                    int.TryParse(parts[1], out int spd) &&
                    int.TryParse(parts[2], out int alt))
                {
                    rows.Add(new[] { hr, spd, alt });
                }
            }
            return rows;
        } // end ParseHrmDataRowsForTest

        private List<long[]> ParseGpxTrackRowsForTest(string gpxPath)
        {
            List<long[]> rows = new List<long[]>();
            XDocument doc = XDocument.Load(gpxPath);

            foreach (XElement trkpt in doc.Descendants().Where(x => x.Name.LocalName == "trkpt"))
            {
                XAttribute latAttr = trkpt.Attribute("lat");
                XAttribute lonAttr = trkpt.Attribute("lon");
                if (latAttr != null && lonAttr != null &&
                    double.TryParse(latAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) &&
                    double.TryParse(lonAttr.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
                {
                    long latUnits = (long)Math.Round(lat * 600000.0);
                    long lonUnits = (long)Math.Round(lon * 600000.0);
                    rows.Add(new[] { latUnits, lonUnits });
                }
            }
            return rows;
        } // end ParseGpxTrackRowsForTest

        private void FindMatchesForTest(string haystack, string needle, string label, StringBuilder sb)
        {
            int idx = haystack.IndexOf(needle, StringComparison.Ordinal);
            List<int> hits = new List<int>();
            while (idx >= 0)
            {
                hits.Add(idx);
                idx = haystack.IndexOf(needle, idx + 1, StringComparison.Ordinal);
            }
            if (hits.Count > 0)
            {
                sb.AppendLine($"  {label,-38}: bits {string.Join(", ", hits)}");
            }
        } // end FindMatchesForTest

    }
    }
