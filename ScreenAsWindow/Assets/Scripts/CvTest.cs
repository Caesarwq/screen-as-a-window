using UnityEngine;
using OpenCvSharp;
using OpenCvSharp.Aruco;

public class CvTest : MonoBehaviour
{
    void Start()
    {
        Debug.Log("OpenCV version: " + Cv2.GetVersionString());
        var dict = CvAruco.GetPredefinedDictionary(PredefinedDictionaryName.Dict4X4_50);
        Debug.Log("ArUco OK: " + (dict != null));
    }
}
