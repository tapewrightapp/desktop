"""Turns the published Real-ESRGAN weights into an ONNX model that Tapewright can run.

Get realesr-general-x4v3.pth (BSD-3-Clause) from the v0.2.5.0 release of
https://github.com/xinntao/Real-ESRGAN and run:

    python -I tools/build-ai-model.py realesr-general-x4v3.pth tapewright-ai.onnx

A .pth file can run code when it is loaded the usual way. This reads only its numbers, and needs nothing but
Python itself.

The model takes and gives whole pictures as bytes in RGB order. It makes them four times as wide and high,
then averages each two by two pixels, which leaves twice the size.

This kind of network can invent texture. So no colour of any pixel may differ from a plain enlargement of the tape
by more than LIMIT. That is enough to remove noise and sharpen lines, but not to draw something new.
"""

import hashlib
import pickletools
import struct
import sys
import zipfile

SHA256 = "8dc7edb9ac80ccdc30c3a5dca6616509367f05fbc184ad95b731f05bece96292"
LIMIT = 24  # Of 255.
UINT8, FLOAT16, FLOAT = 2, 10, 1


def weights(path):
    """Returns name -> little-endian 32-bit numbers, without running anything in the file."""
    data = open(path, "rb").read()
    if hashlib.sha256(data).hexdigest() != SHA256:
        sys.exit("This is not the expected weights file.")
    found, name, storage, previous = {}, None, None, None
    with zipfile.ZipFile(path) as archive:
        root = archive.namelist()[0].split("/")[0]
        for op, value, _ in pickletools.genops(archive.read(f"{root}/data.pkl")):
            if isinstance(value, str):
                if value.startswith("body."):
                    name = value
                elif value.isdigit():
                    storage = value
            if op.name == "BINPERSID" and name:
                found[name] = archive.read(f"{root}/data/{storage}")
    return found


# Just enough of the protobuf format to write a model.
def number(n):
    out = b""
    n &= (1 << 64) - 1
    while n > 127:
        out += bytes([n & 127 | 128])
        n >>= 7
    return out + bytes([n])


def field(key, value):
    if isinstance(value, int):
        return number(key << 3) + number(value)
    if isinstance(value, str):
        value = value.encode()
    return number(key << 3 | 2) + number(len(value)) + value


def attribute(name, value):
    if isinstance(value, int):
        return field(1, name) + field(3, value) + field(20, 2)
    if isinstance(value, str):
        return field(1, name) + field(4, value) + field(20, 3)
    return field(1, name) + b"".join(field(8, v) for v in value) + field(20, 7)


def node(kind, inputs, output, **options):
    return field(1, b"".join(field(1, i) for i in inputs) + field(2, output) + field(4, kind)
                 + b"".join(field(5, attribute(k, v)) for k, v in options.items()))


def tensor(name, shape, kind, raw):
    return field(5, b"".join(field(1, d) for d in shape) + field(2, kind) + field(8, name) + field(9, raw))


def picture(key, name, height, width):
    shape = b"".join(field(1, field(1, d) if isinstance(d, int) else field(2, d)) for d in ("count", height, width, 3))
    return field(key, field(1, name) + field(2, field(1, field(1, UINT8) + field(2, shape))))


def half(raw):
    """Half precision is twice as fast on a graphics card, and looks the same."""
    return struct.pack(f"<{len(raw) // 4}e", *struct.unpack(f"<{len(raw) // 4}f", raw))


def build(found):
    nodes, tensors = [], [tensor("full", [], FLOAT16, struct.pack("<e", 255)), tensor("zero", [], FLOAT16, struct.pack("<e", 0)),
                          tensor("one", [], FLOAT16, struct.pack("<e", 1)), tensor("half", [], FLOAT16, struct.pack("<e", 0.5)),
                          tensor("scales", [4], FLOAT, struct.pack("<4f", 1, 1, 4, 4)),
                          tensor("double", [4], FLOAT, struct.pack("<4f", 1, 1, 2, 2)),
                          tensor("least", [], FLOAT16, struct.pack("<e", -LIMIT / 255)), tensor("most", [], FLOAT16, struct.pack("<e", LIMIT / 255))]
    nodes += [node("Cast", ["picture"], "numbers", to=FLOAT16), node("Div", ["numbers", "full"], "light"),
              node("Transpose", ["light"], "start", perm=[0, 3, 1, 2])]
    layers = sorted({int(n.split(".")[1]) for n in found})
    last, channels = "start", 3
    for layer in layers:
        weight, made = half(found[f"body.{layer}.weight"]), f"layer{layer}"
        if f"body.{layer}.bias" in found:
            bias = half(found[f"body.{layer}.bias"])
            out = len(bias) // 2
            assert len(weight) == out * channels * 9 * 2, f"layer {layer} has an unexpected size"
            tensors += [tensor(f"w{layer}", [out, channels, 3, 3], FLOAT16, weight), tensor(f"b{layer}", [out], FLOAT16, bias)]
            nodes.append(node("Conv", [last, f"w{layer}", f"b{layer}"], made, kernel_shape=[3, 3], pads=[1, 1, 1, 1]))
            channels = out
        else:
            tensors.append(tensor(f"w{layer}", [channels, 1, 1], FLOAT16, weight))
            nodes.append(node("PRelu", [last, f"w{layer}"], made))
        last = made
    assert (len(layers), channels) == (67, 48), "This is not the expected network."
    nodes += [node("DepthToSpace", [last], "detail", blocksize=4, mode="CRD"),
              node("Resize", ["start", "", "scales"], "large", mode="nearest", coordinate_transformation_mode="asymmetric", nearest_mode="floor"),
              node("Add", ["detail", "large"], "sum"), node("AveragePool", ["sum"], "twice", kernel_shape=[2, 2], strides=[2, 2]),
              node("Resize", ["start", "", "double"], "plain", mode="linear", coordinate_transformation_mode="half_pixel"),
              node("Sub", ["twice", "plain"], "change"), node("Clip", ["change", "least", "most"], "allowed"),
              node("Add", ["plain", "allowed"], "limited"), node("Clip", ["limited", "zero", "one"], "clipped"), node("Transpose", ["clipped"], "turned", perm=[0, 2, 3, 1]),
              node("Mul", ["turned", "full"], "scaled"), node("Add", ["scaled", "half"], "rounded"), node("Cast", ["rounded"], "better", to=UINT8)]
    graph = b"".join(nodes) + field(2, "Real-ESRGAN general x4v3, halved") + b"".join(tensors) \
        + picture(11, "picture", "height", "width") + picture(12, "better", "height2", "width2")
    return field(1, 8) + field(2, "Tapewright") + field(7, graph) + field(8, field(1, "") + field(2, 17))


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    open(sys.argv[2], "wb").write(build(weights(sys.argv[1])))
