import torch, torch.nn as nn
from features import N_FEAT, N_CLASSES


class Net(nn.Module):
    """1D-CNN over time. Input (batch, 36, 8)."""
    def __init__(self, widths=(32, 64, 64), n_in=N_FEAT, n_out=N_CLASSES):
        super().__init__()
        layers, c = [], n_in
        for w in widths:
            layers += [nn.Conv1d(c, w, 3, padding=1), nn.BatchNorm1d(w), nn.ReLU()]
            c = w
        self.features = nn.Sequential(*layers)
        self.fc = nn.Linear(c, n_out)

    def forward(self, x):
        return self.fc(self.features(x).mean(dim=2))


def teacher(): return Net((32, 64, 64))
def student(): return Net((16, 32))


class QNet(nn.Module):
    """Same network wrapped with quant/dequant stubs, for quantization-aware training and eager int8."""
    def __init__(self, net):
        super().__init__()
        self.quant = torch.ao.quantization.QuantStub()
        self.features = net.features
        self.fc = net.fc
        self.dequant = torch.ao.quantization.DeQuantStub()

    def forward(self, x):
        x = self.quant(x)
        x = self.features(x).mean(dim=2)
        return self.dequant(self.fc(x))

    def fuse_names(self):
        n = len(self.features) // 3
        return [[f"features.{3*i}", f"features.{3*i+1}", f"features.{3*i+2}"] for i in range(n)]
