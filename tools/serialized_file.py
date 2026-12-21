# Minimal reader / writer for Unity SerializedFile (format 17, Unity 2018.x) - enough to
# rewrite one object (BuildSettings) whose size changes and save a valid file.
import struct


class Obj:
    __slots__ = ("path_id", "start", "size", "type_index", "class_id", "data")


class SerializedFile:
    def __init__(self, raw: bytes):
        self.raw = raw
        meta_size, file_size, self.version, data_offset = struct.unpack_from(">IIII", raw, 0)
        if self.version != 17:
            raise ValueError("unsupported SerializedFile format %d (expected 17)" % self.version)
        self.big_endian = raw[16] != 0
        if self.big_endian:
            raise ValueError("big endian files are not supported")
        self.header_reserved = raw[17:20]
        self.data_offset = data_offset
        p = 20
        end = raw.index(b"\0", p)
        self.unity_version = raw[p:end].decode()
        p = end + 1
        self.platform, = struct.unpack_from("<i", raw, p); p += 4
        self.type_tree = raw[p] != 0; p += 1
        type_count, = struct.unpack_from("<i", raw, p); p += 4
        self.class_ids = []
        types_start = p
        for _ in range(type_count):
            cid, = struct.unpack_from("<i", raw, p); p += 4
            p += 1  # stripped
            sidx, = struct.unpack_from("<h", raw, p); p += 2
            if cid == 114:
                p += 16  # script id
            p += 16  # old type hash
            if self.type_tree:
                nodes, strsize = struct.unpack_from("<ii", raw, p); p += 8
                p += nodes * 24 + strsize
            self.class_ids.append(cid)
        self.types_blob = raw[types_start - 4:p]  # including type count
        obj_count, = struct.unpack_from("<i", raw, p); p += 4
        # object table is 4-byte aligned (relative to the file start, metadata begins at 20)
        self.objects = []
        for _ in range(obj_count):
            p = (p + 3) & ~3
            o = Obj()
            o.path_id, o.start, o.size, o.type_index = struct.unpack_from("<qIIi", raw, p); p += 20
            o.class_id = self.class_ids[o.type_index]
            s = data_offset + o.start
            o.data = raw[s:s + o.size]
            self.objects.append(o)
        self.tail_meta = raw[p:20 + meta_size]  # script types, externals, user info
        self.meta_end = 20 + meta_size

    def find(self, class_id):
        return [o for o in self.objects if o.class_id == class_id]

    def save(self) -> bytes:
        meta = bytearray()
        meta += self.unity_version.encode() + b"\0"
        meta += struct.pack("<i", self.platform)
        meta += bytes([1 if self.type_tree else 0])
        meta += self.types_blob
        meta += struct.pack("<i", len(self.objects))
        pos = 0
        for o in self.objects:
            while (20 + len(meta)) % 4:
                meta += b"\0"
            o.start = pos
            o.size = len(o.data)
            meta += struct.pack("<qIIi", o.path_id, o.start, o.size, o.type_index)
            pos += o.size
            pos = (pos + 7) & ~7
        meta += self.tail_meta
        meta_size = len(meta)
        data_offset = 20 + meta_size
        data_offset = max(data_offset, 4096) if self.data_offset >= 4096 else data_offset
        data_offset = (data_offset + 15) & ~15
        body = bytearray()
        for o in self.objects:
            assert len(body) == o.start
            body += o.data
            while len(body) % 8:
                body += b"\0"
        file_size = data_offset + len(body)
        out = bytearray(struct.pack(">IIII", meta_size, file_size, self.version, data_offset))
        out += bytes([0]) + self.header_reserved
        out += meta
        out += b"\0" * (data_offset - len(out))
        out += body
        return bytes(out)


def read_aligned_string(b, p):
    n, = struct.unpack_from("<i", b, p); p += 4
    s = b[p:p + n].decode("utf-8", "replace"); p += n
    p = (p + 3) & ~3
    return s, p


def read_string_array(b, p):
    n, = struct.unpack_from("<i", b, p); p += 4
    out = []
    for _ in range(n):
        s, p = read_aligned_string(b, p)
        out.append(s)
    return out, p


def write_string_array(items):
    out = bytearray(struct.pack("<i", len(items)))
    for s in items:
        e = s.encode()
        out += struct.pack("<i", len(e)) + e
        while len(out) % 4:
            out += b"\0"
    return bytes(out)
