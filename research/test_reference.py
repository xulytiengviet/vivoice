import unittest
from trit_native import ternary_row
from budget import estimate,t5
class Tests(unittest.TestCase):
    def test_q(self):
        self.assertEqual(ternary_row([-4.,-.1,0.,.1,4.]),([-1,0,0,0,1],4.))
        self.assertEqual(ternary_row([0.,0.]),([0,0],0.))
        with self.assertRaises(ValueError):ternary_row([float("nan")])
    def test_padded_rows(self):
        self.assertEqual(t5(2,7),12)
        b=estimate();self.assertLessEqual(b["total_mib"],50)
        self.assertEqual(b["status"],"DESIGN_ESTIMATE_ONLY")
if __name__=="__main__":unittest.main()
