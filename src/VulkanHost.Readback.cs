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
            public IntPtr Buffer, Memory, Fence, Cmd;
            public ulong Size;
            public bool Inited, Pending;
            public int W, H, Fmt;
        }

        private readonly RbSlot[] _rb = { new RbSlot(), new RbSlot() };
        private int _rbNext;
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
            mai.allocationSize = req.size;
            mai.memoryTypeIndex = (uint)memType;
            if (_allocateMemory(_device, ref mai, IntPtr.Zero, out s.Memory) != 0) return false;
            if (_bindBufferMemory(_device, s.Buffer, s.Memory, 0) != 0) return false;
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
            IntPtr data;
            if (_mapMemory(_device, s.Memory, 0, (ulong)(w * h * 4), 0, out data) != 0) return null;
            byte[] bytes = new byte[w * h * 4];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            _unmapMemory(_device, s.Memory);

            bool rgba = s.Fmt == 37;
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    int src = y * w * 4;
                    if (rgba)
                    {
                        for (int x = 0; x < w; x++)
                        {
                            row[x * 4 + 0] = bytes[src + x * 4 + 2];
                            row[x * 4 + 1] = bytes[src + x * 4 + 1];
                            row[x * 4 + 2] = bytes[src + x * 4 + 0];
                            row[x * 4 + 3] = 255;
                        }
                    }
                    else
                    {
                        for (int x = 0; x < w; x++)
                        {
                            row[x * 4 + 0] = bytes[src + x * 4 + 0];
                            row[x * 4 + 1] = bytes[src + x * 4 + 1];
                            row[x * 4 + 2] = bytes[src + x * 4 + 2];
                            row[x * 4 + 3] = 255;
                        }
                    }
                    Marshal.Copy(row, 0, new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride), w * 4);
                }
            }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }

        internal Bitmap Capture(IntPtr imagePtr, int width, int height)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_VULKAN_NOCAPTURE") == "1") return null;
            if (imagePtr == IntPtr.Zero || width <= 0 || height <= 0) return null;
            int layout = Marshal.ReadInt32(imagePtr, 8);
            IntPtr image = Marshal.ReadIntPtr(imagePtr, 40);
            int fmt = Marshal.ReadInt32(imagePtr, 52);
            if (image == IntPtr.Zero) return null;

            int idx = _rbNext;
            _rbNext ^= 1;
            RbSlot s = _rb[idx];
            if (!InitRb(s)) return null;

            Bitmap result = null;
            if (s.Pending)
            {
                result = ReadRb(s);
                s.Pending = false;
            }
            if (!EnsureRbBuffer(s, width, height, fmt)) return result;
            RecordRb(s, image, layout, width, height);
            return result;
        }
    }
}
