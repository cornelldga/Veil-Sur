/*
 * MainMenu.cs
 *
 * Description: Handles actions in main menu like starting/quitting game.
 */

using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenu : UIScreen
{
    /// <summary>
    /// Starts the game on the intro cutscene, which then loads the tutorial.
    /// </summary>
    public void PlayGame()
    {
        GameManager.Instance.GoToLevel("IntroCutscene");

    }
    
    public void OpenSettings()
    {
        UIManager.Instance.Show(UIManager.UIGroupId.Settings);
    }

    /// <summary>
    /// Quits the game.
    /// </summary>
    public void QuitGame()
    {
        Debug.Log("Quit!");
        Application.Quit();
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
