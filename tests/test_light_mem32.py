"""No windows or OCR. Compare raw BGRA bytes, retry and lifetime of independent slots."""
import unittest
from unittest.mock import patch
import numpy as np
import choice_square_light as fx
from layer_pixels import write_layer


class PrivateEntryQueue(unittest.TestCase):
    def test_private_frame_keeps_same_position_and_can_retry(self):
        source=np.zeros((1152,1008,4),np.uint8)
        rng=np.random.default_rng(32)
        source[280:982,286:720]=rng.integers(0,256,(702,434,4),dtype=np.uint8)
        for bounds in (None,(-352,-358,3100,1890),(-432,-405,1047,1750)):
            projection=fx._entry_projection(source,645,1053)
            expected,x0,y0=fx._entry_upload(projection,645,1053,bounds)
            kwargs=dict(protect=False,extend=True,tier='prismatic',shared=False,bounds=bounds)
            with patch.object(fx,'_decode',side_effect=lambda *args:source.copy()):
                layer,x,y=fx.render(645,1053,'win',105,**kwargs)
                self.assertEqual((x,y,layer.size),(x0,y0,expected.size))
                if bounds is None:
                    self.assertNotEqual(layer.xy,(0,0))
                w,h=layer.size
                target=np.empty(w*h*4+16,np.uint8)
                for color in (0,199):
                    target.fill(color)
                    # Upload failure must permit the same layer to be submitted again,
                    # even if a later frame for this slot has already been decoded.
                    fx.render(645,1053,'win',106,**kwargs)
                    write_layer(target.ctypes.data+8,layer,True)
                    self.assertTrue((target[:8]==color).all() and (target[-8:]==color).all())
                    np.testing.assert_array_equal(target[8:-8],np.frombuffer(expected.bgra,np.uint8))

    def test_preserves_single_channel_strays(self):
        source=np.zeros((1152,1008,4),np.uint8)
        for channel in range(4):
            source[0,0,channel]=1
            with patch.object(fx,'_decode',return_value=source.copy()):
                layer,x,y=fx.render(645,1053,'both',100,protect=False,extend=True,shared=False)
            self.assertEqual(layer.bgra[channel],1)
            self.assertEqual(layer.xy,(0,0))
            source.fill(0)

    def test_first_frame_shared_samples_and_small_frames_never_pack(self):
        source=np.zeros((1152,1008,4),np.uint8)
        with patch.object(fx,'_decode',side_effect=lambda *args:source.copy()), \
                patch.object(fx,'_compact_entry',side_effect=AssertionError('unexpected packing')):
            fx.render(645,1053,'both',fx.ENTRY_START['both'],protect=False,extend=True,shared=False)
            fx.render(322,526,'both',97,protect=False,extend=True,shared=False)
            with patch.object(fx,'_film') as film, patch.object(fx,'_source') as read:
                film.return_value.projected={}
                read.return_value.read.return_value=source
                fx.render(645,1053,'both',97,protect=False,extend=True,shared=True)
