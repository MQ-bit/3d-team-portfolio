using UnityEngine;

namespace BoneBreaker.Enemy
{
    /// <summary>
    /// 테스트 씬용 플레이어·동료 대역. 켜질 때 Party에 등록해 적이 대상으로 삼을 수 있게 한다.
    /// 실제 플레이어(MG)·동료(JH) 코드가 Party에 등록하면 필요 없다.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DummyTarget : MonoBehaviour
    {
        [SerializeField] private ClassType _classType = ClassType.Berserker;
        [SerializeField] private bool _isPlayer = true;

        private void Awake()
        {
            gameObject.layer = _isPlayer ? GameLayers.Player : GameLayers.Companion;
        }

        private void OnEnable()
        {
            Party.Register(new PartyMember(gameObject, _classType, _isPlayer,
                                           GetComponent<IHealth>(), GetComponent<IStatusReceiver>()));
        }

        private void OnDisable()
        {
            Party.Unregister(gameObject);
        }
    }
}
