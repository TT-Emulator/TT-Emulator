using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 最小 Vulkan 后端：创建 instance/device/queue，向核心提供 libretro Vulkan 接口，
    /// 并在每帧把核心的 VkImage 拷回 CPU 显示（不需要交换链/窗口表面）。
    /// </summary>
    internal sealed partial class VulkanHost
    {
        /* 2026-12-01 起 PSV 默认走 Vulkan。颜色问题（设备扩展）和丢设备（并发 submit
           同一个 VkQueue：接口 handle 为 0 导致核心的 locked_queue_submit 不加锁）都已
           修掉，实测 15×12s + 2×30s 零崩溃零丢帧。RETROTOOL_VULKAN=0 强制回 OpenGL。 */
        internal static readonly bool Enabled = Environment.GetEnvironmentVariable("RETROTOOL_VULKAN") != "0";

        private const int VK_STRUCTURE_TYPE_APPLICATION_INFO = 0;
        private const int VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO = 1;
        private const int VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO = 2;
        private const int VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO = 3;
        private const int VK_STRUCTURE_TYPE_SUBMIT_INFO = 4;
        private const int VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO = 5;
        private const int VK_STRUCTURE_TYPE_FENCE_CREATE_INFO = 8;
        private const int VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO = 12;
        private const int VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER = 45;
        private const int VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO = 39;
        private const int VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO = 40;
        private const int VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO = 42;
        private const int VK_STRUCTURE_TYPE_BUFFER_IMAGE_COPY = 69;

        private const uint VK_QUEUE_GRAPHICS_BIT = 1;
        private const uint VK_BUFFER_USAGE_TRANSFER_DST_BIT = 2;
        private const uint VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT = 2;
        private const uint VK_MEMORY_PROPERTY_HOST_COHERENT_BIT = 4;
        private const uint VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT = 2;
        private const uint VK_COMMAND_BUFFER_LEVEL_PRIMARY = 0;
        private const uint VK_IMAGE_ASPECT_COLOR_BIT = 1;
        private const int VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL = 6;
        private const uint VK_PIPELINE_STAGE_ALL_COMMANDS_BIT = 0x10000;
        private const uint VK_PIPELINE_STAGE_TRANSFER_BIT = 0x1000;
        private const uint VK_ACCESS_TRANSFER_READ_BIT = 0x800;
        private const uint VK_ACCESS_SHADER_READ_BIT = 0x20;

        [StructLayout(LayoutKind.Sequential)]
        private struct VkApplicationInfo
        {
            public int sType; public IntPtr pNext; public IntPtr appName; public uint appVersion;
            public IntPtr engineName; public uint engineVersion; public uint apiVersion;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkInstanceCreateInfo
        {
            public int sType; public IntPtr pNext; public uint flags; public IntPtr pApplicationInfo;
            public uint enabledLayerCount; public IntPtr ppEnabledLayerNames;
            public uint enabledExtensionCount; public IntPtr ppEnabledExtensionNames;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkQueueFamilyProperties
        {
            public uint queueFlags; public uint queueCount; public uint timestampValidBits;
            public uint minImageTransferGranularityW, minImageTransferGranularityH, minImageTransferGranularityD;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkDeviceQueueCreateInfo
        {
            public int sType; public IntPtr pNext; public uint flags; public uint queueFamilyIndex;
            public uint queueCount; public IntPtr pQueuePriorities;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkDeviceCreateInfo
        {
            public int sType; public IntPtr pNext; public uint flags;
            public uint queueCreateInfoCount; public IntPtr pQueueCreateInfos;
            public uint enabledLayerCount; public IntPtr ppEnabledLayerNames;
            public uint enabledExtensionCount; public IntPtr ppEnabledExtensionNames;
            public IntPtr pEnabledFeatures;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkMemoryRequirements
        {
            public ulong size; public ulong alignment; public uint memoryTypeBits;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkMemoryType
        {
            public uint propertyFlags; public uint heapIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkMemoryHeap
        {
            public ulong size; public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkPhysicalDeviceMemoryProperties
        {
            public uint memoryTypeCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public VkMemoryType[] memoryTypes;
            public uint memoryHeapCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public VkMemoryHeap[] memoryHeaps;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkMemoryAllocateInfo
        {
            public int sType; public IntPtr pNext; public ulong allocationSize; public uint memoryTypeIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkBufferCreateInfo
        {
            public int sType; public IntPtr pNext; public uint flags; public ulong size; public uint usage;
            public uint sharingMode; public uint queueFamilyIndexCount; public IntPtr pQueueFamilyIndices;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkCommandPoolCreateInfo
        {
            public int sType; public IntPtr pNext; public uint flags; public uint queueFamilyIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkCommandBufferAllocateInfo
        {
            public int sType; public IntPtr pNext; public IntPtr commandPool; public uint level; public uint commandBufferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkCommandBufferBeginInfo
        {
            public int sType; public IntPtr pNext; public uint flags; public IntPtr pInheritanceInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkImageSubresourceRange
        {
            public uint aspectMask; public uint baseMipLevel; public uint levelCount;
            public uint baseArrayLayer; public uint layerCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkImageMemoryBarrier
        {
            public int sType; public IntPtr pNext; public uint srcAccessMask; public uint dstAccessMask;
            public int oldLayout; public int newLayout; public uint srcQueueFamilyIndex; public uint dstQueueFamilyIndex;
            public IntPtr image; public VkImageSubresourceRange subresourceRange;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkBufferImageCopy
        {
            public ulong bufferOffset; public uint bufferRowLength; public uint bufferImageHeight;
            public uint aspectMask; public uint mipLevel; public uint baseArrayLayer; public uint layerCount;
            public int imageOffsetX, imageOffsetY, imageOffsetZ;
            public uint imageExtentW, imageExtentH, imageExtentD;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkSubmitInfo
        {
            public int sType; public IntPtr pNext;
            public uint waitSemaphoreCount; public IntPtr pWaitSemaphores; public IntPtr pWaitDstStageMask;
            public uint commandBufferCount; public IntPtr pCommandBuffers;
            public uint signalSemaphoreCount; public IntPtr pSignalSemaphores;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct VkFenceCreateInfo
        {
            public int sType; public IntPtr pNext; public uint flags;
        }

        [DllImport("vulkan-1.dll")] private static extern int vkCreateInstance(ref VkInstanceCreateInfo ci, IntPtr alloc, out IntPtr instance);
        [DllImport("vulkan-1.dll")] private static extern void vkDestroyInstance(IntPtr instance, IntPtr alloc);
        [DllImport("vulkan-1.dll")] private static extern int vkEnumeratePhysicalDevices(IntPtr instance, ref uint count, IntPtr devices);
        [DllImport("vulkan-1.dll")] private static extern void vkGetPhysicalDeviceQueueFamilyProperties(IntPtr gpu, ref uint count, IntPtr props);
        [DllImport("vulkan-1.dll")] private static extern int vkCreateDevice(IntPtr gpu, ref VkDeviceCreateInfo ci, IntPtr alloc, out IntPtr device);
        [DllImport("vulkan-1.dll")] private static extern void vkDestroyDevice(IntPtr device, IntPtr alloc);
        [DllImport("vulkan-1.dll")] private static extern void vkGetDeviceQueue(IntPtr device, uint family, uint index, out IntPtr queue);
        [DllImport("vulkan-1.dll")] private static extern IntPtr vkGetDeviceProcAddr(IntPtr device, string name);
        [DllImport("vulkan-1.dll")] private static extern IntPtr vkGetInstanceProcAddr(IntPtr instance, string name);
        [DllImport("vulkan-1.dll")] private static extern void vkGetPhysicalDeviceMemoryProperties(IntPtr gpu, ref VkPhysicalDeviceMemoryProperties props);

        private IntPtr _instance, _gpu, _device, _queue;
        private uint _queueFamily;
        private IntPtr _cmdPool, _cmd, _fence, _buffer, _bufferMemory;
        private ulong _bufferSize;
        private int _bufferFormat;

        internal IntPtr Instance { get { return _instance; } }
        internal IntPtr Gpu { get { return _gpu; } }
        internal IntPtr Device { get { return _device; } }
        internal IntPtr Queue { get { return _queue; } }
        internal uint QueueFamily { get { return _queueFamily; } }

        // 设备函数
        private delegate void CmdPipelineBarrierFn(IntPtr cmd, uint srcStage, uint dstStage, uint flags,
            uint memCount, IntPtr mems, uint bufCount, IntPtr bufs, uint imgCount, IntPtr imgs);
        private delegate void CmdCopyImageToBufferFn(IntPtr cmd, IntPtr image, int layout, IntPtr buffer,
            uint regions, IntPtr region);
        private delegate void CmdBeginRenderPassFn(IntPtr cmd, IntPtr info, IntPtr contents);
        private delegate int BeginCommandBufferFn(IntPtr cmd, ref VkCommandBufferBeginInfo info);
        private delegate int EndCommandBufferFn(IntPtr cmd);
        private delegate int ResetCommandBufferFn(IntPtr cmd, uint flags);
        private delegate int QueueSubmitFn(IntPtr queue, uint count, ref VkSubmitInfo info, IntPtr fence);
        private delegate int CreateBufferFn(IntPtr dev, ref VkBufferCreateInfo ci, IntPtr alloc, out IntPtr buffer);
        private delegate void DestroyBufferFn(IntPtr dev, IntPtr buffer, IntPtr alloc);
        private delegate void GetBufferMemoryRequirementsFn(IntPtr dev, IntPtr buffer, ref VkMemoryRequirements req);
        private delegate int AllocateMemoryFn(IntPtr dev, ref VkMemoryAllocateInfo ci, IntPtr alloc, out IntPtr memory);
        private delegate void FreeMemoryFn(IntPtr dev, IntPtr memory, IntPtr alloc);
        private delegate int BindBufferMemoryFn(IntPtr dev, IntPtr buffer, IntPtr memory, ulong offset);
        private delegate int MapMemoryFn(IntPtr dev, IntPtr memory, ulong offset, ulong size, uint flags, out IntPtr data);
        private delegate void UnmapMemoryFn(IntPtr dev, IntPtr memory);
        private delegate int CreateFenceFn(IntPtr dev, ref VkFenceCreateInfo ci, IntPtr alloc, out IntPtr fence);
        private delegate void DestroyFenceFn(IntPtr dev, IntPtr fence, IntPtr alloc);
        private delegate int WaitForFencesFn(IntPtr dev, uint count, IntPtr fences, uint waitAll, ulong timeout);
        private delegate int ResetFencesFn(IntPtr dev, uint count, IntPtr fences);
        private delegate int CreateCommandPoolFn(IntPtr dev, ref VkCommandPoolCreateInfo ci, IntPtr alloc, out IntPtr pool);
        private delegate void DestroyCommandPoolFn(IntPtr dev, IntPtr pool, IntPtr alloc);
        private delegate int AllocateCommandBuffersFn(IntPtr dev, ref VkCommandBufferAllocateInfo ai, IntPtr outCmd);

        private CmdPipelineBarrierFn _cmdPipelineBarrier;
        private CmdCopyImageToBufferFn _cmdCopyImageToBuffer;
        private BeginCommandBufferFn _beginCommandBuffer;
        private EndCommandBufferFn _endCommandBuffer;
        private ResetCommandBufferFn _resetCommandBuffer;
        private QueueSubmitFn _queueSubmit;
        private delegate int QueueWaitIdleFn(IntPtr queue);
        private QueueWaitIdleFn _queueWaitIdle;
        internal void WaitIdle() { try { if (_queueWaitIdle != null) _queueWaitIdle(_queue); } catch { } }
        private CreateBufferFn _createBuffer;
        private DestroyBufferFn _destroyBuffer;
        private GetBufferMemoryRequirementsFn _getBufferMemoryRequirements;
        private AllocateMemoryFn _allocateMemory;
        private FreeMemoryFn _freeMemory;
        private BindBufferMemoryFn _bindBufferMemory;
        private MapMemoryFn _mapMemory;
        private UnmapMemoryFn _unmapMemory;
        private CreateFenceFn _createFence;
        private DestroyFenceFn _destroyFence;
        private WaitForFencesFn _waitForFences;
        private ResetFencesFn _resetFences;
        private CreateCommandPoolFn _createCommandPool;
        private DestroyCommandPoolFn _destroyCommandPool;
        private AllocateCommandBuffersFn _allocateCommandBuffers;

        private readonly object _queueLock = new object();
        private long _frames;

        internal static string LastError;

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroVulkanContext
        {
            public IntPtr gpu;
            public IntPtr device;
            public IntPtr queue;
            public uint queueFamilyIndex;
            public IntPtr presentationQueue;
            public uint presentationQueueFamilyIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroNegotiationVulkan
        {
            public int interface_type;
            public uint interface_version;
            public IntPtr get_application_info;
            public IntPtr create_device;
            public IntPtr destroy_device;
            public IntPtr create_instance;
            public IntPtr create_device2;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr CreateDeviceWrapperFn(IntPtr gpu, IntPtr opaque, IntPtr createInfo);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate bool CreateDevice2Fn(IntPtr context, IntPtr instance, IntPtr gpu, IntPtr surface,
            IntPtr getInstanceProcAddr, IntPtr createDeviceWrapper, IntPtr opaque);

        private IntPtr _negotiationPtr;
        private CreateDevice2Fn _createDevice2;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate bool CreateDevice1Fn(IntPtr context, IntPtr instance, IntPtr gpu, IntPtr surface,
            IntPtr getInstanceProcAddr, IntPtr extensions, uint numExtensions, IntPtr layers, uint numLayers, IntPtr features);
        private CreateDevice1Fn _createDevice1;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void DestroyDeviceFn();
        private DestroyDeviceFn _destroyDevice;
        private CreateDeviceWrapperFn _createDeviceWrapper;

        internal void SetNegotiation(IntPtr ptr)
        {
            _negotiationPtr = ptr;
            if (ptr == IntPtr.Zero) return;
            RetroNegotiationVulkan n = (RetroNegotiationVulkan)Marshal.PtrToStructure(ptr, typeof(RetroNegotiationVulkan));
            /* 以前这里只取 create_device2，而 Vita3K 登记的是 v1 的 create_device（create_device2 为 NULL），
               于是两个回调都是 NULL，设备只能由前端自己建：核心报
               “RetroArch made the device itself”，丢掉 std430/shader interlock 等扩展。 */
            if (n.create_device2 != IntPtr.Zero && n.interface_version >= 2)
                _createDevice2 = (CreateDevice2Fn)Marshal.GetDelegateForFunctionPointer(n.create_device2, typeof(CreateDevice2Fn));
            if (n.create_device != IntPtr.Zero)
                _createDevice1 = (CreateDevice1Fn)Marshal.GetDelegateForFunctionPointer(n.create_device, typeof(CreateDevice1Fn));
        }

        private IntPtr CreateDeviceWrapper(IntPtr gpu, IntPtr opaque, IntPtr createInfo)
        {
            try
            {
                VkDeviceCreateInfo ci = (VkDeviceCreateInfo)Marshal.PtrToStructure(createInfo, typeof(VkDeviceCreateInfo));
                IntPtr dev;
                if (vkCreateDevice(gpu, ref ci, IntPtr.Zero, out dev) != 0) return IntPtr.Zero;
                return dev;
            }
            catch { return IntPtr.Zero; }
        }
        internal bool Create()
        {
            try
            {
                VkApplicationInfo app = new VkApplicationInfo();
                app.sType = VK_STRUCTURE_TYPE_APPLICATION_INFO;
                app.apiVersion = (1u << 22) | (1u << 12); // 1.1
                byte[] name = Encoding.UTF8.GetBytes("RetroTool\0");
                app.appName = Marshal.AllocHGlobal(name.Length);
                Marshal.Copy(name, 0, app.appName, name.Length);
                VkInstanceCreateInfo ci = new VkInstanceCreateInfo();
                ci.sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO;
                IntPtr appPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkApplicationInfo)));
                Marshal.StructureToPtr(app, appPtr, false);
                ci.pApplicationInfo = appPtr;
                int r = vkCreateInstance(ref ci, IntPtr.Zero, out _instance);
                if (r != 0) { LastError = "vkCreateInstance 0x" + r.ToString("X"); return false; }

                uint count = 0;
                vkEnumeratePhysicalDevices(_instance, ref count, IntPtr.Zero);
                if (count == 0) { LastError = "no Vulkan physical device"; return false; }
                IntPtr devs = Marshal.AllocHGlobal((int)count * IntPtr.Size);
                vkEnumeratePhysicalDevices(_instance, ref count, devs);
                _gpu = Marshal.ReadIntPtr(devs, 0);
                Marshal.FreeHGlobal(devs);

                uint qCount = 0;
                vkGetPhysicalDeviceQueueFamilyProperties(_gpu, ref qCount, IntPtr.Zero);
                if (qCount == 0) return false;
                int qSize = Marshal.SizeOf(typeof(VkQueueFamilyProperties));
                IntPtr qProps = Marshal.AllocHGlobal(qSize * (int)qCount);
                vkGetPhysicalDeviceQueueFamilyProperties(_gpu, ref qCount, qProps);
                int chosen = -1;
                for (int i = 0; i < qCount; i++)
                {
                    VkQueueFamilyProperties p = (VkQueueFamilyProperties)Marshal.PtrToStructure(
                        new IntPtr((long)qProps + (long)i * qSize), typeof(VkQueueFamilyProperties));
                    if ((p.queueFlags & VK_QUEUE_GRAPHICS_BIT) != 0) { chosen = i; break; }
                }
                Marshal.FreeHGlobal(qProps);
                if (chosen < 0) { LastError = "no graphics queue"; return false; }
                _queueFamily = (uint)chosen;
                if (_createDevice1 != null)
                {
                    RetroVulkanContext ctx = new RetroVulkanContext();
                    IntPtr ctxPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RetroVulkanContext)));
                    Marshal.StructureToPtr(ctx, ctxPtr, false);
                    IntPtr getInst = vkGetInstanceProcAddr(_instance, "vkGetInstanceProcAddr");
                    bool made = _createDevice1(ctxPtr, _instance, _gpu, IntPtr.Zero, getInst,
                        IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero);
                    if (made)
                    {
                        ctx = (RetroVulkanContext)Marshal.PtrToStructure(ctxPtr, typeof(RetroVulkanContext));
                        _gpu = ctx.gpu; _device = ctx.device; _queue = ctx.queue; _queueFamily = ctx.queueFamilyIndex;
                    }
                    Marshal.FreeHGlobal(ctxPtr);
                }
                if (_createDevice2 != null && _device == IntPtr.Zero)
                {
                    _createDeviceWrapper = new CreateDeviceWrapperFn(CreateDeviceWrapper);
                    RetroVulkanContext ctx = new RetroVulkanContext();
                    IntPtr ctxPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RetroVulkanContext)));
                    Marshal.StructureToPtr(ctx, ctxPtr, false);
                    IntPtr getInst = vkGetInstanceProcAddr(_instance, "vkGetInstanceProcAddr");
                    bool made = _createDevice2(ctxPtr, _instance, _gpu, IntPtr.Zero, getInst,
                        Marshal.GetFunctionPointerForDelegate(_createDeviceWrapper), IntPtr.Zero);
                    if (made)
                    {
                        ctx = (RetroVulkanContext)Marshal.PtrToStructure(ctxPtr, typeof(RetroVulkanContext));
                        _gpu = ctx.gpu; _device = ctx.device; _queue = ctx.queue; _queueFamily = ctx.queueFamilyIndex;
                    }
                    Marshal.FreeHGlobal(ctxPtr);
                }

                if (_device == IntPtr.Zero)
                {
                    float priority = 1.0f;
                    IntPtr prio = Marshal.AllocHGlobal(4);
                    Marshal.Copy(new float[] { priority }, 0, prio, 1);
                    VkDeviceQueueCreateInfo qci = new VkDeviceQueueCreateInfo();
                    qci.sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO;
                    qci.queueFamilyIndex = _queueFamily; qci.queueCount = 1; qci.pQueuePriorities = prio;
                    IntPtr qciPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkDeviceQueueCreateInfo)));
                    Marshal.StructureToPtr(qci, qciPtr, false);
                    VkDeviceCreateInfo dci = new VkDeviceCreateInfo();
                    dci.sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO;
                    dci.queueCreateInfoCount = 1; dci.pQueueCreateInfos = qciPtr;
                    r = vkCreateDevice(_gpu, ref dci, IntPtr.Zero, out _device);
                    if (r != 0) { LastError = "vkCreateDevice 0x" + r.ToString("X"); return false; }
                    vkGetDeviceQueue(_device, _queueFamily, 0, out _queue);
                }

                _cmdPipelineBarrier = (CmdPipelineBarrierFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkCmdPipelineBarrier"), typeof(CmdPipelineBarrierFn));
                _cmdCopyImageToBuffer = (CmdCopyImageToBufferFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkCmdCopyImageToBuffer"), typeof(CmdCopyImageToBufferFn));
                _beginCommandBuffer = (BeginCommandBufferFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkBeginCommandBuffer"), typeof(BeginCommandBufferFn));
                _endCommandBuffer = (EndCommandBufferFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkEndCommandBuffer"), typeof(EndCommandBufferFn));
                _resetCommandBuffer = (ResetCommandBufferFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkResetCommandBuffer"), typeof(ResetCommandBufferFn));
                _queueSubmit = (QueueSubmitFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkQueueSubmit"), typeof(QueueSubmitFn));
                _createBuffer = (CreateBufferFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkCreateBuffer"), typeof(CreateBufferFn));
                _destroyBuffer = (DestroyBufferFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkDestroyBuffer"), typeof(DestroyBufferFn));
                _getBufferMemoryRequirements = (GetBufferMemoryRequirementsFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkGetBufferMemoryRequirements"), typeof(GetBufferMemoryRequirementsFn));
                _allocateMemory = (AllocateMemoryFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkAllocateMemory"), typeof(AllocateMemoryFn));
                _freeMemory = (FreeMemoryFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkFreeMemory"), typeof(FreeMemoryFn));
                _bindBufferMemory = (BindBufferMemoryFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkBindBufferMemory"), typeof(BindBufferMemoryFn));
                _mapMemory = (MapMemoryFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkMapMemory"), typeof(MapMemoryFn));
                _unmapMemory = (UnmapMemoryFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkUnmapMemory"), typeof(UnmapMemoryFn));
                _createFence = (CreateFenceFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkCreateFence"), typeof(CreateFenceFn));
                _destroyFence = (DestroyFenceFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkDestroyFence"), typeof(DestroyFenceFn));
                _waitForFences = (WaitForFencesFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkWaitForFences"), typeof(WaitForFencesFn));
                _resetFences = (ResetFencesFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkResetFences"), typeof(ResetFencesFn));
                _createCommandPool = (CreateCommandPoolFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkCreateCommandPool"), typeof(CreateCommandPoolFn));
                _destroyCommandPool = (DestroyCommandPoolFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkDestroyCommandPool"), typeof(DestroyCommandPoolFn));
                _allocateCommandBuffers = (AllocateCommandBuffersFn)Marshal.GetDelegateForFunctionPointer(
                    vkGetDeviceProcAddr(_device, "vkAllocateCommandBuffers"), typeof(AllocateCommandBuffersFn));

                VkCommandPoolCreateInfo pci = new VkCommandPoolCreateInfo();
                pci.sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO;
                pci.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT;
                pci.queueFamilyIndex = _queueFamily;
                if (_createCommandPool(_device, ref pci, IntPtr.Zero, out _cmdPool) != 0) return false;
                VkCommandBufferAllocateInfo ai = new VkCommandBufferAllocateInfo();
                ai.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO;
                ai.commandPool = _cmdPool; ai.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY; ai.commandBufferCount = 1;
                IntPtr cmdOut = Marshal.AllocHGlobal(IntPtr.Size);
                if (_allocateCommandBuffers(_device, ref ai, cmdOut) != 0) return false;
                _cmd = Marshal.ReadIntPtr(cmdOut);
                Marshal.FreeHGlobal(cmdOut);

                VkFenceCreateInfo fci = new VkFenceCreateInfo();
                fci.sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO;
                if (_createFence(_device, ref fci, IntPtr.Zero, out _fence) != 0) return false;
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
        }

        private bool EnsureBuffer(int w, int h, int format, out int bytesPerPixel)
        {
            bytesPerPixel = 4;
            ulong need = (ulong)w * (ulong)h * 4UL;
            if (_buffer != IntPtr.Zero && _bufferSize >= need && _bufferFormat == format) return true;
            if (_buffer != IntPtr.Zero)
            {
                _destroyBuffer(_device, _buffer, IntPtr.Zero);
                _freeMemory(_device, _bufferMemory, IntPtr.Zero);
                _buffer = IntPtr.Zero; _bufferMemory = IntPtr.Zero;
            }
            VkBufferCreateInfo bci = new VkBufferCreateInfo();
            bci.sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO;
            bci.size = need; bci.usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT;
            bci.sharingMode = 0; // EXCLUSIVE
            if (_createBuffer(_device, ref bci, IntPtr.Zero, out _buffer) != 0) return false;
            VkMemoryRequirements req = new VkMemoryRequirements();
            _getBufferMemoryRequirements(_device, _buffer, ref req);
            VkPhysicalDeviceMemoryProperties props = new VkPhysicalDeviceMemoryProperties();
            vkGetPhysicalDeviceMemoryProperties(_gpu, ref props);
            int memType = -1;
            for (int i = 0; i < props.memoryTypeCount; i++)
            {
                uint flags = props.memoryTypes[i].propertyFlags;
                if ((req.memoryTypeBits & (1u << i)) != 0 &&
                    (flags & (VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT)) ==
                    (VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT))
                {
                    memType = i; break;
                }
            }
            if (memType < 0) return false;
            VkMemoryAllocateInfo mai = new VkMemoryAllocateInfo();
            mai.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO;
            mai.allocationSize = req.size; mai.memoryTypeIndex = (uint)memType;
            if (_allocateMemory(_device, ref mai, IntPtr.Zero, out _bufferMemory) != 0) return false;
            if (_bindBufferMemory(_device, _buffer, _bufferMemory, 0) != 0) return false;
            _bufferSize = need; _bufferFormat = format;
            return true;
        }

        /// <summary>把核心刚 set_image 的 VkImage 拷回 CPU。imagePtr 指向 retro_vulkan_image。</summary>
        internal Bitmap CaptureSync(IntPtr imagePtr, int width, int height)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_VULKAN_NOCAPTURE") == "1") return null;
            if (imagePtr == IntPtr.Zero || width <= 0 || height <= 0) return null;
            long p = imagePtr.ToInt64();
            int layout = Marshal.ReadInt32(imagePtr, 8);
            IntPtr image = Marshal.ReadIntPtr(imagePtr, 40); // create_info.image
            int format = Marshal.ReadInt32(imagePtr, 52);    // create_info.format
            if (image == IntPtr.Zero) return null;
            System.Action<string> tr = delegate(string s)
            {
                if (Environment.GetEnvironmentVariable("RETROTOOL_VULKAN_TRACE") != "1") return;
                try
                {
                    System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "vulkan.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n");
                }
                catch { }
            };
            int bpp;
            if (!EnsureBuffer(width, height, format, out bpp)) return null;
            tr("buffer ok");

            VkCommandBufferBeginInfo begin = new VkCommandBufferBeginInfo();
            begin.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO;
            _resetCommandBuffer(_cmd, 0);
            if (_beginCommandBuffer(_cmd, ref begin) != 0) return null;

            VkImageMemoryBarrier b = new VkImageMemoryBarrier();
            b.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER;
            b.srcAccessMask = VK_ACCESS_SHADER_READ_BIT;
            b.dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
            b.oldLayout = layout;
            b.newLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
            b.srcQueueFamilyIndex = 0xFFFFFFFF; b.dstQueueFamilyIndex = 0xFFFFFFFF;
            b.image = image;
            b.subresourceRange.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
            b.subresourceRange.levelCount = 1; b.subresourceRange.layerCount = 1;
            IntPtr barrierPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkImageMemoryBarrier)));
            Marshal.StructureToPtr(b, barrierPtr, false);
            _cmdPipelineBarrier(_cmd, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0,
                0, IntPtr.Zero, 0, IntPtr.Zero, 1, barrierPtr);
            Marshal.FreeHGlobal(barrierPtr);

            VkBufferImageCopy region = new VkBufferImageCopy();
            region.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
            region.layerCount = 1;
            region.imageExtentW = (uint)width; region.imageExtentH = (uint)height; region.imageExtentD = 1;
            IntPtr regionPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkBufferImageCopy)));
            Marshal.StructureToPtr(region, regionPtr, false);
            tr("copy before");
            _cmdCopyImageToBuffer(_cmd, image, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, _buffer, 1, regionPtr);
            tr("copy after");
            Marshal.FreeHGlobal(regionPtr);

            /* 恢复原布局，核心下一帧还要用 */
            tr("restore before");
            if (layout != VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL)
            {
                VkImageMemoryBarrier rb = b;
                rb.srcAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
                rb.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
                rb.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
                rb.newLayout = layout;
                IntPtr rp = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkImageMemoryBarrier)));
                Marshal.StructureToPtr(rb, rp, false);
                _cmdPipelineBarrier(_cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, 0,
                    0, IntPtr.Zero, 0, IntPtr.Zero, 1, rp);
                Marshal.FreeHGlobal(rp);
            }

            tr("end before");
            if (_endCommandBuffer(_cmd) != 0) return null;
            tr("end after");
            IntPtr cmdPtr = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(cmdPtr, _cmd);
            VkSubmitInfo si = new VkSubmitInfo();
            si.sType = VK_STRUCTURE_TYPE_SUBMIT_INFO;
            si.commandBufferCount = 1; si.pCommandBuffers = cmdPtr;
            lock (_queueLock)
            {
                IntPtr fencePtr = Marshal.AllocHGlobal(IntPtr.Size);
                Marshal.WriteIntPtr(fencePtr, _fence);
                tr("fence reset before");
                _resetFences(_device, 1, fencePtr);
                tr("submit before");
                if (_queueSubmit(_queue, 1, ref si, _fence) != 0) { Marshal.FreeHGlobal(fencePtr); Marshal.FreeHGlobal(cmdPtr); return null; }
                tr("submit after");
                int wr = Environment.GetEnvironmentVariable("RETROTOOL_VULKAN_NOWAIT") == "1" ? 0 : _waitForFences(_device, 1, fencePtr, 1, 1000000000UL);
                Marshal.FreeHGlobal(fencePtr);
                Marshal.FreeHGlobal(cmdPtr);
                tr("wait done " + wr);
                if (wr != 0) return null;
            }

            IntPtr data;
            tr("map before");
            if (_mapMemory(_device, _bufferMemory, 0, (ulong)(width * height * 4), 0, out data) != 0) return null;
            byte[] bytes = new byte[width * height * 4];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            _unmapMemory(_device, _bufferMemory);

            bool rgba = format == 37; // VK_FORMAT_R8G8B8A8_UNORM
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[width * 4];
                for (int y = 0; y < height; y++)
                {
                    int src = y * width * 4;
                    if (rgba)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            row[x * 4 + 0] = bytes[src + x * 4 + 2];
                            row[x * 4 + 1] = bytes[src + x * 4 + 1];
                            row[x * 4 + 2] = bytes[src + x * 4 + 0];
                            row[x * 4 + 3] = 255;
                        }
                    }
                    else
                    {
                        for (int x = 0; x < width; x++)
                        {
                            row[x * 4 + 0] = bytes[src + x * 4 + 0];
                            row[x * 4 + 1] = bytes[src + x * 4 + 1];
                            row[x * 4 + 2] = bytes[src + x * 4 + 2];
                            row[x * 4 + 3] = 255;
                        }
                    }
                    Marshal.Copy(row, 0, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), width * 4);
                }
            }
            finally { bmp.UnlockBits(bd); }
            _frames++;
            return bmp;
        }

        // ---------------- libretro Vulkan 接口 ----------------
        [StructLayout(LayoutKind.Sequential)]
        private struct RetroHwRenderInterfaceVulkan
        {
            public int interface_type;
            public uint interface_version;
            public IntPtr handle;
            public IntPtr instance;
            public IntPtr gpu;
            public IntPtr device;
            public IntPtr get_device_proc_addr;
            public IntPtr get_instance_proc_addr;
            public IntPtr queue;
            public uint queue_index;
            public IntPtr set_image;
            public IntPtr get_sync_index;
            public IntPtr get_sync_index_mask;
            public IntPtr set_command_buffers;
            public IntPtr wait_sync_index;
            public IntPtr lock_queue;
            public IntPtr unlock_queue;
            public IntPtr set_signal_semaphore;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetImageCb(IntPtr handle, IntPtr image, uint numSemaphores, IntPtr semaphores, uint srcQueueFamily);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint GetSyncIndexCb(IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint GetSyncMaskCb(IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetCommandBuffersCb(IntPtr handle, uint num, IntPtr cmds);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void WaitSyncCb(IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void LockQueueCb(IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void UnlockQueueCb(IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetSignalSemaphoreCb(IntPtr handle, IntPtr semaphore);

        private RetroHwRenderInterfaceVulkan _iface;
        private IntPtr _ifacePtr;
        private SetImageCb _setImageCb;
        private GetSyncIndexCb _getSyncIndexCb;
        private GetSyncMaskCb _getSyncMaskCb;
        private SetCommandBuffersCb _setCommandBuffersCb;
        private WaitSyncCb _waitSyncCb;
        private LockQueueCb _lockQueueCb;
        private UnlockQueueCb _unlockQueueCb;
        private SetSignalSemaphoreCb _setSignalSemaphoreCb;
        internal IntPtr CurrentImage;
        private uint _syncIndex;
        private IntPtr _ifaceHandle;

        internal IntPtr BuildInterface()
        {
            if (_ifacePtr != IntPtr.Zero) return _ifacePtr;
            _setImageCb = delegate(IntPtr h, IntPtr image, uint n, IntPtr sems, uint src) { CurrentImage = image; };
            _getSyncIndexCb = delegate(IntPtr h) { uint v = _syncIndex; _syncIndex = (_syncIndex + 1) % 3; return v; };
            _getSyncMaskCb = delegate(IntPtr h) { return 7u; };
            _setCommandBuffersCb = delegate(IntPtr h, uint n, IntPtr cmds) { };
            _waitSyncCb = delegate(IntPtr h) { };
            _lockQueueCb = delegate(IntPtr h) { Monitor.Enter(_queueLock); };
            _unlockQueueCb = delegate(IntPtr h) { Monitor.Exit(_queueLock); };
            _setSignalSemaphoreCb = delegate(IntPtr h, IntPtr sem) { };

            _iface = new RetroHwRenderInterfaceVulkan();
            _iface.interface_type = 0; // RETRO_HW_RENDER_INTERFACE_VULKAN
            _iface.interface_version = 5;
            /* handle 必须非空：核心的 VKState::locked_queue_submit 只有在
               `libretro_lock_queue && libretro_queue_handle` 都非空时才去调前端的
               lock_queue。留 0 的话渲染线程的 submit 完全不加锁，会和 retro_run
               的 submit 并发打到同一个 VkQueue——校验层报
               UNASSIGNED-Threading-MultipleThreads-Write，驱动随后报错丢设备。
               这里给一个稳定非零令牌，回调里用不到它的值。 */
            if (_ifaceHandle == IntPtr.Zero) _ifaceHandle = Marshal.AllocHGlobal(8);
            _iface.handle = _ifaceHandle;
            _iface.instance = _instance;
            _iface.gpu = _gpu;
            _iface.device = _device;
            _iface.get_device_proc_addr = vkGetInstanceProcAddr(_instance, "vkGetDeviceProcAddr");
            _iface.get_instance_proc_addr = vkGetInstanceProcAddr(_instance, "vkGetInstanceProcAddr");
            _iface.queue = _queue;
            _iface.queue_index = _queueFamily;
            _iface.set_image = Marshal.GetFunctionPointerForDelegate(_setImageCb);
            _iface.get_sync_index = Marshal.GetFunctionPointerForDelegate(_getSyncIndexCb);
            _iface.get_sync_index_mask = Marshal.GetFunctionPointerForDelegate(_getSyncMaskCb);
            _iface.set_command_buffers = Marshal.GetFunctionPointerForDelegate(_setCommandBuffersCb);
            _iface.wait_sync_index = Marshal.GetFunctionPointerForDelegate(_waitSyncCb);
            _iface.lock_queue = Marshal.GetFunctionPointerForDelegate(_lockQueueCb);
            _iface.unlock_queue = Marshal.GetFunctionPointerForDelegate(_unlockQueueCb);
            _iface.set_signal_semaphore = Marshal.GetFunctionPointerForDelegate(_setSignalSemaphoreCb);
            _ifacePtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(RetroHwRenderInterfaceVulkan)));
            Marshal.StructureToPtr(_iface, _ifacePtr, false);
            return _ifacePtr;
        }
        internal void Destroy()
        {
            try
            {
                if (_device != IntPtr.Zero)
                {
                    if (_fence != IntPtr.Zero) _destroyFence(_device, _fence, IntPtr.Zero);
                    if (_cmdPool != IntPtr.Zero) _destroyCommandPool(_device, _cmdPool, IntPtr.Zero);
                    if (_buffer != IntPtr.Zero) _destroyBuffer(_device, _buffer, IntPtr.Zero);
                    if (_bufferMemory != IntPtr.Zero) _freeMemory(_device, _bufferMemory, IntPtr.Zero);
                    vkDestroyDevice(_device, IntPtr.Zero);
                }
                if (_instance != IntPtr.Zero) vkDestroyInstance(_instance, IntPtr.Zero);
            }
            catch { }
            _device = _instance = IntPtr.Zero;
            if (_ifaceHandle != IntPtr.Zero) { Marshal.FreeHGlobal(_ifaceHandle); _ifaceHandle = IntPtr.Zero; }
            _ifacePtr = IntPtr.Zero;
        }
    }
}
