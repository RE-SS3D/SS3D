using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Networking;
using SS3D.Systems.PlayerControl;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
  // Guards: Boot → Intro → network session → Game for a Play Mode host, which every PlayMode fixture needs · Not cheaper because: the flow is scene loading and FishNet startup
  [Category(TestCategories.Prerequisites)]
  public class PlayModePrerequisites : PlayModeTest
  {
    [UnityTest]
    [Order(-100)]
    public IEnumerator HostSession_ReachesLobby()
    {
      yield return LoadAndSetInLobby(NetworkType.Host);
      Assert.AreEqual("Game", SceneManager.GetActiveScene().name);
    }

    // 2026-12-05 nightly: each server start left its login handler registered on the NetworkManager, so
    // from the second session on a stopped session's handler took the login and the host never came online.
    [UnityTest]
    [Order(-99)]
    public IEnumerator SecondHostSession_StillLogsTheHostIn()
    {
      yield return LoadAndSetInLobby(NetworkType.Host);
      yield return LoadAndSetInLobby(NetworkType.Host);

      float deadline = Time.time + 5f;
      while (!SubSystems.Get<PlayerSubSystem>().OnlinePlayers.Any() && Time.time < deadline)
      {
        yield return null;
      }

      Assert.IsTrue(SubSystems.Get<PlayerSubSystem>().OnlinePlayers.Any(), "The host is not online in its second session");
    }

    protected override bool UseMockUpInputs() => false;
  }
}
