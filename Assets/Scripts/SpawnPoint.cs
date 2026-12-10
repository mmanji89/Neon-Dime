using UnityEngine;

/// <summary>
/// 敵の出現位置。部屋の "Spawns" オブジェクトの子として配置する。
/// 敵プレハブとウェーブ番号(0 = 最初のウェーブ)を設定すると、
/// RoomController が戦闘開始時にその位置へ敵を出す。
/// </summary>
public class SpawnPoint : MonoBehaviour
{
    public Enemy prefab;    // 出す敵のプレハブ
    public int wave;        // 何番目のウェーブで出すか

    // Sceneビューで位置が分かるよう丸を描く(赤: 1波目、黄: 2波目以降)
    void OnDrawGizmos()
    {
        Gizmos.color = wave == 0 ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(transform.position, 0.5f);
    }
}
