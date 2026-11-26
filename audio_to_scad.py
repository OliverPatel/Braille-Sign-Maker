import numpy as np
from scipy.io import wavfile

# Load the WAV file
sample_rate, data = wavfile.read('audio/hell.wav')

# Convert stereo to mono
if len(data.shape) > 1:
    data = data.mean(axis=1)

# Downsample (adjust target_points based on how detailed your print can be)
target_points = 1000 
step = max(1, len(data) // target_points)
downsampled = data#[::step][:target_points]

# Normalize values between -1.0 and 1.0
normalized = downsampled / np.max(np.abs(downsampled))


# Export as an OpenSCAD array
with open('sound_data.scad', 'w') as f:
    f.write('sound_wave = [\n')
    for val in normalized:
        f.write(f'  {val:.4f},\n')
    f.write('];\n')
