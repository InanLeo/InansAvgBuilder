using System.Collections;
using System.Collections.Generic;
using UnityEngine;



namespace VISUALNOVEL
{


    public class VNDatabaseLinkSetup : MonoBehaviour
    {
        public void SetupExternalLinks()
        {
            GameSession session = VNManager.Session;
            VariableStore.CreateVariable("VN.mainCharName", "",
                () => session.File.playerName,
                value => session.File.playerName = value);
        }
    }
}
