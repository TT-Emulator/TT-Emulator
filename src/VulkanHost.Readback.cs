using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RetroTool
{
    internal sealed partial class VulkanHost
    {
        private sealed class RbSlot
        {
            public IntPtr Buffer, Memory, Fence, Cmd, Mapped;
            public IntPtr[] DibPtr = new IntPtr[2];
            public Bitmap[] DibBmp = new Bitmap[2];
            public int DibIdx, DibW, DibH;
            public ulong Size;
            public bool Inited, Pending;
            public int W, H, Fmt;
        }

        private readonly RbSlot[] _rb = { new RbSlot(), new RbSlot() };
        private int _rbNext;
        /// <summary>回读是否当场完成（见 Capture 里的说明）。</summary>
        private static readonly bool _syncRead = Environment.GetEnvironmentVariable("RETROTOOL_VK_SYNCREAD") == "1";
        private static void LogRb(string s) { try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "vulkan.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\\r\\n"); } catch { } }
        private long _capCount, _capReadTicks, _capRecTicks;

        private bool InitRb(RbSlot s)
        {
            if (s.Inited) return true;
            VkCommandBufferAllocateInfo ai = new VkCommandBufferAllocateInfo();
            ai.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO;
            ai.commandPool = _cmdPool;
            ai.level = VK_COMMAND_BUFFER_LEVEL_PRIMARY;
            ai.commandBufferCount = 1;
            IntPtr outp = Marshal.AllocHGlobal(IntPtr.Size);
            int r = _allocateCommandBuffers(_device, ref ai, outp);
            s.Cmd = Marshal.ReadIntPtr(outp);
            Marshal.FreeHGlobal(outp);
            if (r != 0) return false;
            VkFenceCreateInfo fci = new VkFenceCreateInfo();
            fci.sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO;
            if (_createFence(_device, ref fci, IntPtr.Zero, out s.Fence) != 0) return false;
            s.Inited = true;
            return true;
        }

        private bool EnsureRbBuffer(RbSlot s, int w, int h, int fmt)
        {
            ulong need = (ulong)w * (ulong)h * 4UL;
            if (s.Buffer != IntPtr.Zero && s.Size >= need && s.Fmt == fmt) return true;
            if (s.Buffer != IntPtr.Zero)
            {
                _destroyBuffer(_device, s.Buffer, IntPtr.Zero);
                _freeMemory(_device, s.Memory, IntPtr.Zero);
                s.Buffer = IntPtr.Zero; s.Memory = IntPtr.Zero;
            }
            VkBufferCreateInfo bci = new VkBufferCreateInfo();
            bci.sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO;
            bci.size = need;
            bci.usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT;
            bci.sharingMode = 0;
            if (_createBuffer(_device, ref bci, IntPtr.Zero, out s.Buffer) != 0) return false;
            VkMemoryRequirements req = new VkMemoryRequirements();
            _getBufferMemoryRequirements(_device, s.Buffer, ref req);
            VkPhysicalDeviceMemoryProperties props = new VkPhysicalDeviceMemoryProperties();
            vkGetPhysicalDeviceMemoryProperties(_gpu, ref props);
            int memType = -1; int bestScore = -1;
            for (int i = 0; i < props.memoryTypeCount; i++)
            {
                uint flags = props.memoryTypes[i].propertyFlags;
                if ((req.memoryTypeBits & (1u << i)) == 0) continue;
                if ((flags & VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT) == 0) continue;
                int score = 0;
                if ((flags & VK_MEMORY_PROPERTY_HOST_COHERENT_BIT) != 0) score += 2;
                if ((flags & 0x8u) != 0) score += 4; // HOST_CACHED
                if (score > bestScore) { bestScore = score; memType = i; }
            }
            if (memType < 0) return false;
            VkMemoryAllocateInfo mai = new VkMemoryAllocateInfo();
            mai.sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO;
            mai.allocationSize = req.size;
            mai.memoryTypeIndex = (uint)memType;
            if (_allocateMemory(_device, ref mai, IntPtr.Zero, out s.Memory) != 0) return false;
            if (_bindBufferMemory(_device, s.Buffer, s.Memory, 0) != 0) return false;
            if (_mapMemory(_device, s.Memory, 0, need, 0, out s.Mapped) != 0) return false;
            s.Size = need; s.Fmt = fmt;
            return true;
        }

        private void RecordRb(RbSlot s, IntPtr image, int layout, int w, int h)
        {
            VkCommandBufferBeginInfo begin = new VkCommandBufferBeginInfo();
            begin.sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO;
            _resetCommandBuffer(s.Cmd, 0);
            _beginCommandBuffer(s.Cmd, ref begin);

            VkImageMemoryBarrier b = new VkImageMemoryBarrier();
            b.sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER;
            b.srcAccessMask = VK_ACCESS_SHADER_READ_BIT;
            b.dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
            b.oldLayout = layout;
            b.newLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
            b.srcQueueFamilyIndex = 0xFFFFFFFF;
            b.dstQueueFamilyIndex = 0xFFFFFFFF;
            b.image = image;
            b.subresourceRange.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
            b.subresourceRange.levelCount = 1;
            b.subresourceRange.layerCount = 1;
            IntPtr bp = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkImageMemoryBarrier)));
            Marshal.StructureToPtr(b, bp, false);
            _cmdPipelineBarrier(s.Cmd, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT, 0,
                0, IntPtr.Zero, 0, IntPtr.Zero, 1, bp);
            Marshal.FreeHGlobal(bp);

            VkBufferImageCopy region = new VkBufferImageCopy();
            region.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
            region.layerCount = 1;
            region.imageExtentW = (uint)w;
            region.imageExtentH = (uint)h;
            region.imageExtentD = 1;
            IntPtr rp = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkBufferImageCopy)));
            Marshal.StructureToPtr(region, rp, false);
            _cmdCopyImageToBuffer(s.Cmd, image, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, s.Buffer, 1, rp);
            Marshal.FreeHGlobal(rp);

            if (layout != VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL)
            {
                VkImageMemoryBarrier rb = b;
                rb.srcAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
                rb.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
                rb.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
                rb.newLayout = layout;
                IntPtr rp2 = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VkImageMemoryBarrier)));
                Marshal.StructureToPtr(rb, rp2, false);
                _cmdPipelineBarrier(s.Cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, 0,
                    0, IntPtr.Zero, 0, IntPtr.Zero, 1, rp2);
                Marshal.FreeHGlobal(rp2);
            }
            _endCommandBuffer(s.Cmd);

            IntPtr cmdPtr = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(cmdPtr, s.Cmd);
            VkSubmitInfo si = new VkSubmitInfo();
            si.sType = VK_STRUCTURE_TYPE_SUBMIT_INFO;
            si.commandBufferCount = 1;
            si.pCommandBuffers = cmdPtr;
            IntPtr fencePtr = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(fencePtr, s.Fence);
            lock (_queueLock)
            {
                _resetFences(_device, 1, fencePtr);
                _queueSubmit(_queue, 1, ref si, s.Fence);
            }
            Marshal.FreeHGlobal(fencePtr);
            Marshal.FreeHGlobal(cmdPtr);
            s.W = w; s.H = h; s.Fmt = s.Fmt; s.Pending = true;
        }

        private Bitmap ReadRb(RbSlot s)
        {
            IntPtr fencePtr = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(fencePtr, s.Fence);
            int wr = _waitForFences(_device, 1, fencePtr, 1, 1000000000UL);
            Marshal.FreeHGlobal(fencePtr);
            if (wr != 0) return null;
            int w = s.W, h = s.H;
            if (s.Mapped == IntPtr.Zero) return null;
            bool rgba = s.Fmt == 37;
            if (s.DibW != w || s.DibH != h)
            {
                s.DibPtr = new IntPtr[2];
                s.DibBmp = new Bitmap[2];
                for (int q = 0; q < 2; q++)
                {
                    s.DibPtr[q] = Marshal.AllocHGlobal(w * h * 4);
                    s.DibBmp[q] = new Bitmap(w, h, w * 4, PixelFormat.Format32bppArgb, s.DibPtr[q]);
                }
                s.DibW = w; s.DibH = h; s.DibIdx = 0;
            }
            s.DibIdx ^= 1;
            unsafe
            {
                byte* dstp = (byte*)s.DibPtr[s.DibIdx];
                if (rgba)
                {
                    uint* srcp = (uint*)s.Mapped;
                    int n = w * h;
                    for (int k = 0; k < n; k++)
                    {
                        uint v = srcp[k];
                        dstp[k * 4 + 0] = (byte)((v >> 16) & 0xFF);
                        dstp[k * 4 + 1] = (byte)((v >> 8) & 0xFF);
                        dstp[k * 4 + 2] = (byte)(v & 0xFF);
                        dstp[k * 4 + 3] = 255;
                    }
                }
                else
                {
                    byte* srcp = (byte*)s.Mapped;
                    for (int k = 0; k < w * h * 4; k++) dstp[k] = srcp[k];
                }
            }
            return s.DibBmp[s.DibIdx];
        }

        internal void DestroyRb()
        {
            for (int i = 0; i < _rb.Length; i++)
            {
                RbSlot s = _rb[i];
                if (!s.Inited) continue;
                try
                {
                    if (s.Pending)
                    {
                        IntPtr fp = Marshal.AllocHGlobal(IntPtr.Size); Marshal.WriteIntPtr(fp, s.Fence);
                        _waitForFences(_device, 1, fp, 1, 1000000000UL); Marshal.FreeHGlobal(fp);
                    }
                    if (s.Buffer != IntPtr.Zero) _destroyBuffer(_device, s.Buffer, IntPtr.Zero);
                    if (s.Memory != IntPtr.Zero) _freeMemory(_device, s.Memory, IntPtr.Zero);
                    if (s.Fence != IntPtr.Zero) _destroyFence(_device, s.Fence, IntPtr.Zero);
                }
                catch { }
                s.Buffer = s.Memory = s.Fence = IntPtr.Zero;
                s.Inited = false; s.Pending = false;
            }
        }

        internal Bitmap Capture(IntPtr imagePtr, int width, int height)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_VULKAN_NOCAPTURE") == "1") return null;
            if (imagePtr == IntPtr.Zero || width <= 0 || height <= 0) return null;
            int layout = Marshal.ReadInt32(imagePtr, 8);
            IntPtr image = Marshal.ReadIntPtr(imagePtr, 40);
            int fmt = Marshal.ReadInt32(imagePtr, 52);
            if (image == IntPtr.Zero) return null;

            _capCount++;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            int idx = _rbNext;
            _rbNext ^= 1;
            RbSlot s = _rb[idx];
            if (!InitRb(s)) { LogRb("InitRb failed"); return null; }

            Bitmap result = null;
            if (s.Pending)
            {
                result = ReadRb(s);
                s.Pending = false;
                if (result == null) LogRb("ReadRb null " + s.W + "x" + s.H);
            }
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!EnsureRbBuffer(s, width, height, fmt)) { LogRb("EnsureRbBuffer failed " + width + "x" + height + " fmt=" + fmt); return result; }
            if (Environment.GetEnvironmentVariable("RETROTOOL_VK_QUEUEWAIT") == "1") WaitIdle();
            RecordRb(s, image, layout, width, height);
            /* RETROTOOL_VK_SYNCREAD=1：当场等回读栅栏，而不是隔一帧异步取。
               异步版会让"核心已经开始复用/重建这张呈现图"与"前端的拷贝还排着队"
               重叠——实测 Vulkan 下会丢设备（日志 `vk::Queue::submit: ErrorDeviceLost`，
               进程 0xC0000409）。同步只多花一次 fence 等待（1440×816 约 2ms）。 */
            bool syncRead = _syncRead;
            if (syncRead)
            {
                Bitmap now = ReadRb(s);
                s.Pending = false;
                if (now != null) result = now;
                else LogRb("sync ReadRb null " + s.W + "x" + s.H);
            }
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            _capReadTicks += t1 - t0; _capRecTicks += t2 - t1;
            if (_capCount % 60 == 0)
            {
                LogRb("cap# " + _capCount + " read=" + (_capReadTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / 60).ToString("0.0") +
                    " rec=" + (_capRecTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / 60).ToString("0.0"));
                _capReadTicks = 0; _capRecTicks = 0;
            }
            return result;
        }
    }
}
